"""Checks the Fault Replay fixtures against the real detector rules."""
import json
from pathlib import Path

import pytest

from app.anomaly import Thresholds, evaluate
from app.schemas import EvaluateRequest

REPLAY = Path(__file__).resolve().parents[2] / "replay"
EXPECTED = json.loads((REPLAY / "tests" / "expected.json").read_text(encoding="utf-8"))
METRICS = ("motorTemperatureC", "stopRetryCount")


def limits(warning_c):
    return Thresholds(motor_temperature_c=(float(warning_c), 85.0))


def detect(reading, history, warning_c):
    request = {"equipmentId": "AMR-004", "timestampUtc": "2027-01-01T00:00:00Z", "reading": reading, "history": history}
    return evaluate(EvaluateRequest.model_validate(request), limits(warning_c)).results


def replay(vehicle, warning_c):
    history, found = [], []
    for sample in vehicle["samples"]:
        reading = {m: sample[m] for m in METRICS}
        for r in detect(reading, history, warning_c):
            assert r.method == "threshold"
            found.append({"second": sample["second"], "metric": r.metric, "severity": r.severity,
                          "value": r.observed_value, "limit": r.threshold_value})
        history.append(reading)  # the current sample is never part of its own history
    return found


@pytest.mark.parametrize("run", EXPECTED["runs"], ids=lambda r: f"{r['fixture']}-{r['warningC']}")
def test_detector_matches_the_reviewed_results(run):
    fixture = json.loads((REPLAY / "fixtures" / f"{run['fixture']}.json").read_text(encoding="utf-8"))
    for vehicle in fixture["vehicles"]:
        expected = run["detections"] if vehicle["id"] == EXPECTED["vehicle"] else []
        assert replay(vehicle, run["warningC"]) == expected, vehicle["id"]


@pytest.mark.parametrize("warning_c", [65, 70])
@pytest.mark.parametrize(("offset", "severity"), [(-0.1, None), (0, "WARNING"), (0.1, "WARNING")])
def test_warning_boundary(warning_c, offset, severity):
    results = detect({"motorTemperatureC": warning_c + offset}, [], warning_c)
    assert [r.severity for r in results] == ([severity] if severity else [])


@pytest.mark.parametrize("warning_c", [65, 70])
@pytest.mark.parametrize(("value", "severity"), [(84.9, "WARNING"), (85, "CRITICAL"), (85.1, "CRITICAL")])
def test_critical_boundary_does_not_move_with_the_warning_limit(warning_c, value, severity):
    assert [r.severity for r in detect({"motorTemperatureC": value}, [], warning_c)] == [severity]


def test_overriding_the_limit_leaves_the_default_alone():
    detect({"motorTemperatureC": 66}, [], 65)
    assert Thresholds().motor_temperature_c == (70.0, 85.0)
