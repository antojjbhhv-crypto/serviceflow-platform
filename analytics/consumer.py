from __future__ import annotations

import json
import logging
import os
import time
from datetime import datetime
from decimal import Decimal
from typing import Any
from uuid import UUID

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
DEAD_LETTER_EXCHANGE = "serviceflow.events.dlx"
DEAD_LETTER_QUEUE = "serviceflow.events.dlq"
RETRY_EXCHANGE = "serviceflow.events.retry"
RETRY_QUEUE = "serviceflow.events.retry"
SCHEMA_VERSION = 1

PREFETCH_COUNT = int(os.getenv("PREFETCH_COUNT", "10"))
MAX_RETRIES = int(os.getenv("MAX_RETRIES", "3"))
RETRY_DELAY_MS = int(os.getenv("RETRY_DELAY_MS", "5000"))
ACK_DELAY_SECONDS = float(os.getenv("CONSUMER_ACK_DELAY_SECONDS", "0"))
RECONNECT_DELAY_SECONDS = float(os.getenv("CONSUMER_RECONNECT_DELAY_SECONDS", "5"))

logger = logging.getLogger("serviceflow.analytics.consumer")


class EventValidationError(ValueError):
    pass


def parse_envelope(body: bytes) -> dict[str, Any]:
    try:
        text = body.decode("utf-8")
    except UnicodeDecodeError as error:
        raise EventValidationError("invalid_utf8") from error

    try:
        envelope = json.loads(text)
    except json.JSONDecodeError as error:
        raise EventValidationError("invalid_json") from error

    if not isinstance(envelope, dict):
        raise EventValidationError("envelope_not_object")

    for field in ("eventId", "eventType", "schemaVersion", "occurredAt", "payload"):
        if field not in envelope:
            raise EventValidationError(f"missing_{field}")

    schema_version = envelope["schemaVersion"]
    if type(schema_version) is not int or schema_version != SCHEMA_VERSION:
        raise EventValidationError("unsupported_schema_version")

    try:
        UUID(str(envelope["eventId"]))
    except (ValueError, TypeError, AttributeError) as error:
        raise EventValidationError("invalid_event_id") from error

    if not isinstance(envelope["eventType"], str) or not envelope["eventType"].strip():
        raise EventValidationError("invalid_event_type")

    if not isinstance(envelope["occurredAt"], str):
        raise EventValidationError("invalid_occurred_at")

    try:
        occurred_at = datetime.fromisoformat(envelope["occurredAt"].replace("Z", "+00:00"))
    except ValueError as error:
        raise EventValidationError("invalid_occurred_at") from error

    if occurred_at.tzinfo is None or occurred_at.utcoffset() is None:
        raise EventValidationError("invalid_occurred_at")

    if not isinstance(envelope["payload"], dict):
        raise EventValidationError("invalid_payload")

    return envelope


def read_retry_count(properties: pika.BasicProperties) -> int:
    raw = (properties.headers or {}).get("x-retry-count", 0)
    if isinstance(raw, bool):
        raise EventValidationError("invalid_retry_header")
    if isinstance(raw, float) and not raw.is_integer():
        raise EventValidationError("invalid_retry_header")
    if isinstance(raw, Decimal) and (not raw.is_finite() or raw != raw.to_integral_value()):
        raise EventValidationError("invalid_retry_header")
    try:
        value = int(raw)
    except (TypeError, ValueError, OverflowError) as error:
        raise EventValidationError("invalid_retry_header") from error
    if value < 0:
        raise EventValidationError("invalid_retry_header")
    return value


def ensure_schema(connection: psycopg.Connection) -> None:
    with connection.cursor() as cursor:
        cursor.execute(
            """
            CREATE TABLE IF NOT EXISTS analytics_processed_events (
                event_id uuid PRIMARY KEY,
                event_type text NOT NULL,
                schema_version integer NOT NULL,
                occurred_at timestamp with time zone NOT NULL,
                processed_at timestamp with time zone NOT NULL DEFAULT clock_timestamp()
            )
            """
        )
        cursor.execute(
            """
            CREATE TABLE IF NOT EXISTS analytics_event_projection (
                event_type text NOT NULL,
                event_date date NOT NULL,
                event_count bigint NOT NULL,
                PRIMARY KEY (event_type, event_date)
            )
            """
        )
        cursor.execute(
            """
            CREATE TABLE IF NOT EXISTS analytics_consumer_stats (
                metric text PRIMARY KEY,
                value bigint NOT NULL
            )
            """
        )
    connection.commit()


def bump_stat(connection: psycopg.Connection, metric: str, amount: int = 1) -> None:
    with connection.cursor() as cursor:
        cursor.execute(
            """
            INSERT INTO analytics_consumer_stats (metric, value)
            VALUES (%s, %s)
            ON CONFLICT (metric) DO UPDATE
            SET value = analytics_consumer_stats.value + EXCLUDED.value
            """,
            (metric, amount),
        )


def process_event(connection: psycopg.Connection, envelope: dict[str, Any]) -> str:
    event_id = UUID(str(envelope["eventId"]))
    occurred_at = datetime.fromisoformat(str(envelope["occurredAt"]).replace("Z", "+00:00"))

    with connection.transaction():
        with connection.cursor() as cursor:
            cursor.execute(
                """
                INSERT INTO analytics_processed_events (event_id, event_type, schema_version, occurred_at)
                VALUES (%s, %s, %s, %s)
                ON CONFLICT (event_id) DO NOTHING
                RETURNING event_id
                """,
                (event_id, envelope["eventType"], envelope["schemaVersion"], occurred_at),
            )
            if cursor.fetchone() is None:
                bump_stat(connection, "duplicates")
                return "duplicate"

            cursor.execute(
                """
                INSERT INTO analytics_event_projection (event_type, event_date, event_count)
                VALUES (%s, %s, 1)
                ON CONFLICT (event_type, event_date) DO UPDATE
                SET event_count = analytics_event_projection.event_count + 1
                """,
                (envelope["eventType"], occurred_at.date()),
            )
            bump_stat(connection, "processed")

    return "processed"


def read_stats(connection: psycopg.Connection) -> dict[str, int]:
    with connection.cursor(row_factory=dict_row) as cursor:
        cursor.execute("SELECT metric, value FROM analytics_consumer_stats ORDER BY metric")
        return {row["metric"]: int(row["value"]) for row in cursor.fetchall()}


class AnalyticsConsumer:
    def __init__(self) -> None:
        self._connection: pika.BlockingConnection | None = None
        self._channel: pika.adapters.blocking_connection.BlockingChannel | None = None
        self._publish_channel: pika.adapters.blocking_connection.BlockingChannel | None = None
        self._database: psycopg.Connection | None = None

    def connect(self) -> None:
        parameters = pika.URLParameters(RABBITMQ_URL)
        parameters.heartbeat = 30
        parameters.blocked_connection_timeout = 30
        self._connection = pika.BlockingConnection(parameters)
        self._channel = self._connection.channel()
        self._channel.basic_qos(prefetch_count=PREFETCH_COUNT)
        self._publish_channel = self._connection.channel()
        self._publish_channel.confirm_delivery()
        self._declare_topology(self._channel)
        self._channel.basic_consume(
            queue=QUEUE,
            on_message_callback=self._on_message,
            auto_ack=False,
        )
        logger.info("Consuming %s with prefetch=%s", QUEUE, PREFETCH_COUNT)

    @staticmethod
    def _declare_topology(channel: pika.adapters.blocking_connection.BlockingChannel) -> None:
        channel.exchange_declare(exchange=EXCHANGE, exchange_type="topic", durable=True)
        channel.exchange_declare(exchange=DEAD_LETTER_EXCHANGE, exchange_type="direct", durable=True)
        channel.exchange_declare(exchange=RETRY_EXCHANGE, exchange_type="direct", durable=True)
        channel.queue_declare(
            queue=QUEUE,
            durable=True,
            arguments={
                "x-dead-letter-exchange": DEAD_LETTER_EXCHANGE,
                "x-dead-letter-routing-key": "dead",
            },
        )
        channel.queue_bind(queue=QUEUE, exchange=EXCHANGE, routing_key="#")
        channel.queue_declare(queue=DEAD_LETTER_QUEUE, durable=True)
        channel.queue_bind(
            queue=DEAD_LETTER_QUEUE,
            exchange=DEAD_LETTER_EXCHANGE,
            routing_key="dead",
        )
        channel.queue_declare(
            queue=RETRY_QUEUE,
            durable=True,
            arguments={
                "x-message-ttl": RETRY_DELAY_MS,
                "x-dead-letter-exchange": EXCHANGE,
                "x-dead-letter-routing-key": "retry",
            },
        )
        channel.queue_bind(queue=RETRY_QUEUE, exchange=RETRY_EXCHANGE, routing_key="retry")

    def _database_connection(self) -> psycopg.Connection:
        if self._database is None or self._database.closed:
            self._database = psycopg.connect(DATABASE_URL)
            ensure_schema(self._database)
        return self._database

    def _reset_database(self) -> None:
        if self._database is not None:
            try:
                self._database.close()
            except psycopg.Error:
                pass
        self._database = None

    def _record_stat(self, metric: str) -> None:
        try:
            connection = psycopg.connect(DATABASE_URL)
            try:
                ensure_schema(connection)
                with connection.transaction():
                    bump_stat(connection, metric)
            finally:
                connection.close()
        except psycopg.Error as error:
            logger.warning("Could not record %s metric: %s", metric, error)

    def _publish_dead(self, body: bytes, properties: pika.BasicProperties, reason: str) -> None:
        if self._publish_channel is None:
            raise RuntimeError("Publisher channel is not connected.")
        headers = dict(properties.headers or {})
        headers["x-failure-reason"] = reason[:300]
        self._publish_channel.basic_publish(
            exchange=DEAD_LETTER_EXCHANGE,
            routing_key="dead",
            body=body,
            mandatory=True,
            properties=pika.BasicProperties(
                content_type=properties.content_type or "application/json",
                delivery_mode=2,
                message_id=properties.message_id,
                headers=headers,
            ),
        )

    def _publish_retry(
        self,
        body: bytes,
        properties: pika.BasicProperties,
        attempts: int,
        reason: str,
    ) -> None:
        if self._publish_channel is None:
            raise RuntimeError("Publisher channel is not connected.")
        headers = dict(properties.headers or {})
        headers["x-retry-count"] = attempts
        headers["x-last-error"] = reason[:300]
        self._publish_channel.basic_publish(
            exchange=RETRY_EXCHANGE,
            routing_key="retry",
            body=body,
            mandatory=True,
            properties=pika.BasicProperties(
                content_type=properties.content_type or "application/json",
                delivery_mode=2,
                message_id=properties.message_id,
                headers=headers,
            ),
        )

    def _dead_letter(
        self,
        channel: pika.adapters.blocking_connection.BlockingChannel,
        method: pika.spec.Basic.Deliver,
        properties: pika.BasicProperties,
        body: bytes,
        reason: str,
    ) -> None:
        try:
            self._publish_dead(body, properties, reason)
            channel.basic_ack(method.delivery_tag)
            self._record_stat("dead_lettered")
            logger.warning("Dead-lettered %s: %s", properties.message_id, reason)
        except Exception:
            channel.basic_nack(method.delivery_tag, requeue=True)
            raise

    def _retry(
        self,
        channel: pika.adapters.blocking_connection.BlockingChannel,
        method: pika.spec.Basic.Deliver,
        properties: pika.BasicProperties,
        body: bytes,
        reason: str,
        current_attempts: int,
    ) -> None:
        attempts = current_attempts + 1
        if attempts > MAX_RETRIES:
            self._dead_letter(channel, method, properties, body, f"retry_exhausted:{reason}")
            return

        try:
            self._publish_retry(body, properties, attempts, reason)
            channel.basic_ack(method.delivery_tag)
            self._record_stat("retried")
            logger.warning("Retry %s/%s for %s: %s", attempts, MAX_RETRIES, properties.message_id, reason)
        except Exception:
            channel.basic_nack(method.delivery_tag, requeue=True)
            raise

    def _on_message(
        self,
        channel: pika.adapters.blocking_connection.BlockingChannel,
        method: pika.spec.Basic.Deliver,
        properties: pika.BasicProperties,
        body: bytes,
    ) -> None:
        try:
            retry_count = read_retry_count(properties)
        except EventValidationError as error:
            self._dead_letter(channel, method, properties, body, f"validation:{error}")
            return

        try:
            envelope = parse_envelope(body)
        except EventValidationError as error:
            self._dead_letter(channel, method, properties, body, f"validation:{error}")
            return

        try:
            result = process_event(self._database_connection(), envelope)
        except psycopg.Error as error:
            self._reset_database()
            self._retry(channel, method, properties, body, f"database:{error}", retry_count)
            return
        except Exception as error:
            self._retry(channel, method, properties, body, f"unexpected:{error}", retry_count)
            return

        if ACK_DELAY_SECONDS > 0:
            time.sleep(ACK_DELAY_SECONDS)

        channel.basic_ack(method.delivery_tag)
        logger.info("Processed %s (%s)", envelope["eventId"], result)

    def run(self) -> None:
        if self._channel is None:
            self.connect()
        self._channel.start_consuming()

    def close(self) -> None:
        if self._publish_channel is not None and self._publish_channel.is_open:
            self._publish_channel.close()
        if self._channel is not None and self._channel.is_open:
            self._channel.close()
        if self._connection is not None and self._connection.is_open:
            self._connection.close()
        self._reset_database()


def main() -> None:
    logging.basicConfig(
        level=os.getenv("LOG_LEVEL", "INFO"),
        format="%(asctime)s %(levelname)s %(name)s %(message)s",
    )
    while True:
        consumer = AnalyticsConsumer()
        try:
            consumer.connect()
            consumer.run()
        except KeyboardInterrupt:
            consumer.close()
            return
        except Exception as error:
            logger.error("Consumer connection lost: %s", error)
            consumer.close()
            time.sleep(RECONNECT_DELAY_SECONDS)


if __name__ == "__main__":
    main()
