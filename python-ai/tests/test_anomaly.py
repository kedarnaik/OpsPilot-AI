import json
import random

import pytest
from fastapi.testclient import TestClient

from app.anomaly import DEFAULT, evaluate
from app.main import app
from app.schemas import EvaluateRequest

client = TestClient(app)

NORMAL = dict(motorTemperatureC=45.0, batteryPercent=80.0, vibrationIndex=0.25, taskDurationSeconds=120.0, stopRetryCount=0)


def req(reading=None, history=None, eq="AMR-004"):
    return {"equipmentId": eq, "timestampUtc": "2026-09-30T10:00:00Z", "reading": dict(NORMAL) if reading is None else reading, "history": history or []}


def normal_history(n=30, seed=1):
    """Stable simulated baseline mirroring the .NET NORMAL scenario ranges."""
    rnd = random.Random(seed)
    return [dict(motorTemperatureC=45 + rnd.uniform(-3, 3), batteryPercent=80.0, vibrationIndex=0.25 + rnd.uniform(-0.05, 0.05),
                 taskDurationSeconds=120 + rnd.uniform(-9.6, 9.6), stopRetryCount=rnd.choice([0, 0, 0, 1])) for _ in range(n)]


def run(body):
    return evaluate(EvaluateRequest.model_validate(body))


# ---- normal telemetry ----
def test_normal_reading_is_not_anomalous():
    r = run(req())
    assert r.is_anomaly is False and r.results == []
    assert r.skipped_metrics == []


def test_long_normal_run_never_flags_anything():
    hist = []
    rnd = random.Random(7)
    for i in range(500):
        reading = dict(motorTemperatureC=45 + rnd.uniform(-3, 3), batteryPercent=max(20.0, 90 - i * 0.15 % 70),
                       vibrationIndex=0.25 + rnd.uniform(-0.05, 0.05), taskDurationSeconds=120 + rnd.uniform(-9.6, 9.6),
                       stopRetryCount=1 if rnd.random() < 0.05 else 0)
        r = run(req(reading, hist[-30:]))
        assert not r.is_anomaly, f"false positive at step {i}: {r.results}"
        hist.append(reading)


# ---- thresholds ----
def test_high_temperature_warning_and_critical():
    w = run(req({**NORMAL, "motorTemperatureC": 82.0}))
    assert w.is_anomaly and w.results[0].metric == "motorTemperatureC"
    assert (w.results[0].method, w.results[0].severity, w.results[0].threshold_value) == ("threshold", "WARNING", 70.0)
    assert "82" in w.results[0].explanation and "70" in w.results[0].explanation
    c = run(req({**NORMAL, "motorTemperatureC": 91.0}))
    assert c.results[0].severity == "CRITICAL" and c.results[0].threshold_value == 85.0


def test_low_battery_is_detected_as_below_threshold():
    r = run(req({**NORMAL, "batteryPercent": 12.0}))
    assert [(x.metric, x.severity) for x in r.results] == [("batteryPercent", "WARNING")]
    assert run(req({**NORMAL, "batteryPercent": 5.0})).results[0].severity == "CRITICAL"
    assert not run(req({**NORMAL, "batteryPercent": 20.0})).is_anomaly


def test_stop_retry_rate_exceeding_baseline():
    assert run(req({**NORMAL, "stopRetryCount": 3})).results[0].severity == "WARNING"
    assert run(req({**NORMAL, "stopRetryCount": 8})).results[0].severity == "CRITICAL"
    assert not run(req({**NORMAL, "stopRetryCount": 2})).is_anomaly


def test_threshold_boundaries_are_inclusive():
    assert run(req({**NORMAL, "motorTemperatureC": 70.0})).is_anomaly
    assert not run(req({**NORMAL, "motorTemperatureC": 69.99})).is_anomaly


# ---- delayed tasks ----
def test_repeated_delay_detected_after_three_slow_tasks():
    hist = [{**NORMAL, "taskDurationSeconds": d} for d in (120, 125, 190, 195)]
    r = run(req({**NORMAL, "taskDurationSeconds": 200.0}, hist))
    methods = {(x.metric, x.method) for x in r.results}
    assert ("taskDurationSeconds", "repeated-delay") in methods
    assert ("taskDurationSeconds", "threshold") in methods
    delay = next(x for x in r.results if x.method == "repeated-delay")
    assert "3 of the last 5" in delay.explanation


def test_single_slow_task_is_not_a_repeated_delay():
    hist = [{**NORMAL, "taskDurationSeconds": 120}] * 4
    r = run(req({**NORMAL, "taskDurationSeconds": 200.0}, hist))
    assert [x.method for x in r.results] == ["threshold"]


# ---- rolling baseline ----
def test_rolling_baseline_flags_sudden_jump_below_thresholds():
    r = run(req({**NORMAL, "motorTemperatureC": 62.0}, normal_history()))  # below 70 C limit but far above 45 C baseline
    assert r.is_anomaly
    res = r.results[0]
    assert res.method == "rolling-baseline" and res.metric == "motorTemperatureC"
    assert res.baseline_value == pytest.approx(45, abs=2) and res.deviation > 4


def test_drop_below_baseline_is_treated_as_recovery_not_anomaly():
    hot = [{**NORMAL, "motorTemperatureC": 60.0 + (i % 3) * 0.5} for i in range(30)]
    assert not run(req({**NORMAL, "motorTemperatureC": 45.0}, hot)).is_anomaly


def test_rolling_baseline_needs_enough_history():
    assert not run(req({**NORMAL, "motorTemperatureC": 62.0}, normal_history(5))).is_anomaly


def test_baseline_is_suppressed_when_threshold_already_explains_metric():
    r = run(req({**NORMAL, "motorTemperatureC": 90.0}, normal_history()))
    assert [x.method for x in r.results if x.metric == "motorTemperatureC"] == ["threshold"]


# ---- missing / invalid ----
def test_missing_metrics_are_skipped_not_guessed():
    r = run(req({"motorTemperatureC": 45.0}))
    assert r.evaluated_metrics == ["motorTemperatureC"]
    assert set(r.skipped_metrics) == {"batteryPercent", "vibrationIndex", "taskDurationSeconds", "stopRetryCount"}
    assert not r.is_anomaly


def test_empty_reading_is_rejected():
    assert client.post("/anomalies/evaluate", json=req({})).status_code == 422


@pytest.mark.parametrize("bad", [{"motorTemperatureC": 999}, {"batteryPercent": -5}, {"vibrationIndex": "abc"}, {"stopRetryCount": 1e9}])
def test_invalid_values_are_rejected(bad):
    assert client.post("/anomalies/evaluate", json=req({**NORMAL, **bad})).status_code == 422


def test_non_finite_values_are_rejected():
    body = json.dumps(req({**NORMAL, "motorTemperatureC": "NaN"}))
    assert client.post("/anomalies/evaluate", content=body, headers={"content-type": "application/json"}).status_code == 422


def test_unknown_fields_and_missing_equipment_id_are_rejected():
    assert client.post("/anomalies/evaluate", json={**req(), "surprise": 1}).status_code == 422
    assert client.post("/anomalies/evaluate", json={"reading": NORMAL}).status_code == 422


# ---- structure and determinism ----
def test_http_response_structure_uses_camel_case():
    res = client.post("/anomalies/evaluate", json=req({**NORMAL, "motorTemperatureC": 82.0}))
    assert res.status_code == 200
    body = res.json()
    assert set(body) == {"equipmentId", "timestampUtc", "isAnomaly", "results", "evaluatedMetrics", "skippedMetrics", "detectorVersion", "note"}
    assert set(body["results"][0]) >= {"metric", "observedValue", "method", "severity", "thresholdValue", "explanation"}
    assert body["isAnomaly"] is True and body["results"][0]["metric"] == "motorTemperatureC"


def test_same_input_gives_identical_output_repeatedly():
    body = req({**NORMAL, "motorTemperatureC": 82.0, "stopRetryCount": 4}, normal_history())
    first = client.post("/anomalies/evaluate", json=body).json()
    for _ in range(25):
        assert client.post("/anomalies/evaluate", json=body).json() == first


def test_results_are_sorted_critical_first():
    r = run(req({**NORMAL, "motorTemperatureC": 75.0, "stopRetryCount": 9}))
    assert [x.severity for x in r.results] == ["CRITICAL", "WARNING"]


def test_health_and_config_endpoints():
    assert client.get("/health").json()["status"] == "ok"
    cfg = client.get("/anomalies/config").json()
    assert "simulation" in cfg["note"].lower() and cfg["thresholds"]["motor_temperature_c"] == [70.0, 85.0]
    assert DEFAULT.baseline_z == 4.0
