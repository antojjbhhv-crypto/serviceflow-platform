import json
import os
import uuid
from datetime import datetime, timezone
from decimal import Decimal
from types import SimpleNamespace

import pika
import pytest
import psycopg

import consumer

TEST_DATABASE_URL = os.getenv("ANALYTICS_TEST_DATABASE_URL")


def make_envelope(**overrides):
    envelope = {
        "eventId": str(uuid.uuid4()),
        "eventType": "CustomerCreated",
        "schemaVersion": 1,
        "occurredAt": datetime(2026, 12, 14, 10, 0, tzinfo=timezone.utc).isoformat(),
        "payload": {"customerId": str(uuid.uuid4()), "name": "Test Customer"},
    }
    envelope.update(overrides)
    return envelope


def encode(envelope):
    return json.dumps(envelope, separators=(",", ":")).encode("utf-8")


def test_valid_envelope_is_accepted():
    envelope = make_envelope()
    parsed = consumer.parse_envelope(encode(envelope))
    assert parsed["eventId"] == envelope["eventId"]


@pytest.mark.parametrize(
    "body, reason",
    [
        (b"", "invalid_json"),
        (b"{not-json", "invalid_json"),
        (b"[]", "envelope_not_object"),
        (b"\xff\xfe", "invalid_utf8"),
    ],
)
def test_malformed_body_is_rejected(body, reason):
    with pytest.raises(consumer.EventValidationError, match=reason):
        consumer.parse_envelope(body)


@pytest.mark.parametrize("field", ["eventId", "eventType", "schemaVersion", "occurredAt", "payload"])
def test_missing_field_is_rejected(field):
    envelope = make_envelope()
    del envelope[field]
    with pytest.raises(consumer.EventValidationError, match=f"missing_{field}"):
        consumer.parse_envelope(encode(envelope))


@pytest.mark.parametrize(
    "overrides, reason",
    [
        ({"schemaVersion": 2}, "unsupported_schema_version"),
        ({"schemaVersion": True}, "unsupported_schema_version"),
        ({"schemaVersion": 1.0}, "unsupported_schema_version"),
        ({"occurredAt": "2026-12-14T10:00:00"}, "invalid_occurred_at"),
        ({"eventId": "not-a-uuid"}, "invalid_event_id"),
        ({"eventType": "  "}, "invalid_event_type"),
        ({"occurredAt": "not-a-date"}, "invalid_occurred_at"),
        ({"payload": "not-an-object"}, "invalid_payload"),
    ],
)
def test_invalid_fields_are_rejected(overrides, reason):
    with pytest.raises(consumer.EventValidationError, match=reason):
        consumer.parse_envelope(encode(make_envelope(**overrides)))


@pytest.mark.skipif(not TEST_DATABASE_URL, reason="ANALYTICS_TEST_DATABASE_URL is not configured")
def test_process_event_is_idempotent_in_postgresql():
    with psycopg.connect(TEST_DATABASE_URL) as connection:
        consumer.ensure_schema(connection)
        with connection.cursor() as cursor:
            cursor.execute(
                "TRUNCATE analytics_processed_events, analytics_event_projection, analytics_consumer_stats"
            )
        connection.commit()

        envelope = make_envelope()

        assert consumer.process_event(connection, envelope) == "processed"
        assert consumer.process_event(connection, envelope) == "duplicate"

        with connection.cursor() as cursor:
            cursor.execute("SELECT count(*) FROM analytics_processed_events")
            assert cursor.fetchone()[0] == 1
            cursor.execute(
                "SELECT event_count FROM analytics_event_projection WHERE event_type = %s",
                (envelope["eventType"],),
            )
            assert cursor.fetchone()[0] == 1

        stats = consumer.read_stats(connection)
        assert stats["processed"] == 1
        assert stats["duplicates"] == 1


@pytest.mark.parametrize("header", ["invalid", -1, True, 1.5, Decimal("1.5"), Decimal("-0.5"), Decimal("NaN"), Decimal("Infinity"), Decimal("-Infinity")])
def test_invalid_retry_header_is_rejected(header):
    properties = pika.BasicProperties(headers={"x-retry-count": header})
    with pytest.raises(consumer.EventValidationError, match="invalid_retry_header"):
        consumer.read_retry_count(properties)


@pytest.mark.parametrize("headers, expected", [({"x-retry-count": 3}, 3), ({"x-retry-count": "3"}, 3), ({"x-retry-count": Decimal("3.0")}, 3), ({}, 0)])
def test_valid_retry_header_is_read(headers, expected):
    properties = pika.BasicProperties(headers=headers)
    assert consumer.read_retry_count(properties) == expected


class FailingPublisher:
    def basic_publish(self, **kwargs):
        raise pika.exceptions.AMQPConnectionError("publisher connection lost")


class RecordingConsumerChannel:
    def __init__(self):
        self.acked = []
        self.nacked = []

    def basic_ack(self, delivery_tag):
        self.acked.append(delivery_tag)

    def basic_nack(self, delivery_tag, requeue=False):
        self.nacked.append((delivery_tag, requeue))


def test_dead_letter_does_not_ack_when_publish_fails():
    subject = consumer.AnalyticsConsumer()
    subject._publish_channel = FailingPublisher()
    channel = RecordingConsumerChannel()
    properties = pika.BasicProperties(headers={}, message_id=str(uuid.uuid4()))

    with pytest.raises(pika.exceptions.AMQPConnectionError):
        subject._dead_letter(
            channel,
            SimpleNamespace(delivery_tag=7),
            properties,
            b"{}",
            "validation:test",
        )

    assert channel.acked == []
    assert channel.nacked == [(7, True)]


def test_retry_does_not_ack_when_publish_fails():
    subject = consumer.AnalyticsConsumer()
    subject._publish_channel = FailingPublisher()
    channel = RecordingConsumerChannel()
    properties = pika.BasicProperties(headers={"x-retry-count": 1}, message_id=str(uuid.uuid4()))

    with pytest.raises(pika.exceptions.AMQPConnectionError):
        subject._retry(
            channel,
            SimpleNamespace(delivery_tag=8),
            properties,
            b"{}",
            "database:test",
            1,
        )

    assert channel.acked == []
    assert channel.nacked == [(8, True)]
