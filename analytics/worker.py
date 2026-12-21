from __future__ import annotations

import json
import os
import time
from typing import Any

import pika
import psycopg
from psycopg.rows import dict_row

DATABASE_URL = os.getenv(
    "DATABASE_URL",
    "postgresql://serviceflow:serviceflow@localhost:5432/serviceflow",
)
RABBITMQ_URL = os.getenv("RABBITMQ_URL", "amqp://guest:guest@rabbitmq:5672/%2F")
EXCHANGE = "serviceflow.events"
QUEUE = "serviceflow.events.analytics"


def fetch_pending(connection: psycopg.Connection) -> list[dict[str, Any]]:
    with connection.cursor() as cursor:
        cursor.execute(
            """
            SELECT id, type, payload::text AS payload, occurred_at
            FROM outbox_events
            WHERE published_at IS NULL
            ORDER BY occurred_at
            FOR UPDATE SKIP LOCKED
            LIMIT 50
            """
        )
        return list(cursor.fetchall())


def publish(events: list[dict[str, Any]]) -> None:
    parameters = pika.URLParameters(RABBITMQ_URL)
    connection = pika.BlockingConnection(parameters)

    try:
        channel = connection.channel()
        channel.confirm_delivery()
        channel.exchange_declare(exchange=EXCHANGE, exchange_type="topic", durable=True)
        channel.exchange_declare(exchange="serviceflow.events.dlx", exchange_type="direct", durable=True)
        channel.exchange_declare(exchange="serviceflow.events.retry", exchange_type="direct", durable=True)
        channel.queue_declare(
            queue=QUEUE,
            durable=True,
            arguments={
                "x-dead-letter-exchange": "serviceflow.events.dlx",
                "x-dead-letter-routing-key": "dead",
            },
        )
        channel.queue_bind(exchange=EXCHANGE, queue=QUEUE, routing_key="#")

        for event in events:
            envelope = {
                "eventId": str(event["id"]),
                "eventType": event["type"],
                "schemaVersion": 1,
                "occurredAt": event["occurred_at"].isoformat(),
                "payload": json.loads(event["payload"]),
            }
            channel.basic_publish(
                exchange=EXCHANGE,
                routing_key=event["type"],
                body=json.dumps(envelope, separators=(",", ":")).encode("utf-8"),
                mandatory=True,
                properties=pika.BasicProperties(
                    content_type="application/json",
                    delivery_mode=2,
                    message_id=str(event["id"]),
                ),
            )
    finally:
        connection.close()


def mark_published(connection: psycopg.Connection, events: list[dict[str, Any]]) -> None:
    with connection.cursor() as cursor:
        cursor.executemany(
            "UPDATE outbox_events SET published_at = clock_timestamp() WHERE id = %s",
            [(event["id"],) for event in events],
        )


def drain_once() -> int:
    with psycopg.connect(DATABASE_URL, row_factory=dict_row) as connection:
        events = fetch_pending(connection)

        if not events:
            return 0

        publish(events)
        mark_published(connection, events)
        connection.commit()
        return len(events)


def main() -> None:
    print(f"Outbox worker publishing to {RABBITMQ_URL} exchange {EXCHANGE}", flush=True)

    while True:
        try:
            count = drain_once()
            if count:
                print(f"Published {count} outbox events", flush=True)
        except Exception as error:  # noqa: BLE001 - worker must survive broker/DB outages
            print(f"Outbox worker error: {error}", flush=True)

        time.sleep(5)


if __name__ == "__main__":
    main()
