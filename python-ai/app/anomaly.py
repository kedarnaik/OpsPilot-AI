"""Stage A anomaly detection: deterministic thresholds plus simple rolling statistics.

All limits are SIMULATION ASSUMPTIONS for this demo. They are not manufacturer safety limits and
are not derived from real equipment data. No machine learning and no confidence scores are used.
"""
from dataclasses import dataclass
from statistics import mean, pstdev
from typing import Optional

from .schemas import AnomalyResult, EvaluateRequest, EvaluateResponse, METRICS, Reading

DETECTOR_VERSION = "stage-a-1"
NOTE = (
    "Thresholds and baselines are illustrative simulation assumptions, not manufacturer limits. "
    "Results are rule-based, not calibrated failure probabilities."
)


@dataclass(frozen=True)
class Thresholds:
    # (warning, critical). "above" metrics alarm when value >= limit; "below" metrics when value <= limit.
    motor_temperature_c: tuple = (70.0, 85.0)
    vibration_index: tuple = (0.5, 1.0)
    task_duration_seconds: tuple = (180.0, 300.0)
    stop_retry_count: tuple = (3.0, 6.0)
    battery_percent: tuple = (15.0, 8.0)
    # Repeated task delays: at least `delay_min_hits` of the last `delay_window` readings (current included)
    # exceed the task-duration warning limit.
    delay_window: int = 5
    delay_min_hits: int = 3
    # Rolling baseline (z-score) on temperature, vibration and task duration.
    baseline_window: int = 30
    baseline_min_samples: int = 12
    baseline_z: float = 4.0
    baseline_min_relative_change: float = 0.05


DEFAULT = Thresholds()

_ABOVE = {
    "motorTemperatureC": ("motor_temperature_c", "C", "Motor temperature"),
    "vibrationIndex": ("vibration_index", "index units", "Vibration index"),
    "taskDurationSeconds": ("task_duration_seconds", "s", "Task duration"),
    "stopRetryCount": ("stop_retry_count", "stops/retries", "Stop/retry count"),
}
_BASELINE_METRICS = ("motorTemperatureC", "vibrationIndex", "taskDurationSeconds")


def _threshold_results(reading: Reading, t: Thresholds) -> list[AnomalyResult]:
    out: list[AnomalyResult] = []
    for metric, (attr, unit, label) in _ABOVE.items():
        value = reading.get(metric)
        if value is None:
            continue
        warn, crit = getattr(t, attr)
        if value >= crit:
            sev, limit = "CRITICAL", crit
        elif value >= warn:
            sev, limit = "WARNING", warn
        else:
            continue
        out.append(AnomalyResult(
            metric=metric, observed_value=value, method="threshold", severity=sev, threshold_value=limit,
            explanation=(f"{label} {value:g} {unit} is at or above the configured {sev.lower()} limit "
                         f"of {limit:g} {unit} (simulation assumption).")))

    battery = reading.battery_percent
    if battery is not None:
        warn, crit = t.battery_percent
        if battery <= crit:
            sev, limit = "CRITICAL", crit
        elif battery <= warn:
            sev, limit = "WARNING", warn
        else:
            return out
        out.append(AnomalyResult(
            metric="batteryPercent", observed_value=battery, method="threshold", severity=sev, threshold_value=limit,
            explanation=(f"Battery {battery:g} % is at or below the configured {sev.lower()} limit "
                         f"of {limit:g} % (simulation assumption).")))
    return out


def _repeated_delay(reading: Reading, history: list, t: Thresholds) -> Optional[AnomalyResult]:
    current = reading.task_duration_seconds
    if current is None:
        return None
    recent = [h.task_duration_seconds for h in history if h.task_duration_seconds is not None]
    window = (recent + [current])[-t.delay_window:]
    warn, crit = t.task_duration_seconds
    hits = [d for d in window if d >= warn]
    if len(hits) < t.delay_min_hits or current < warn:
        return None
    crit_hits = sum(1 for d in window if d >= crit)
    sev = "CRITICAL" if crit_hits >= t.delay_min_hits else "WARNING"
    return AnomalyResult(
        metric="taskDurationSeconds", observed_value=current, method="repeated-delay", severity=sev,
        threshold_value=warn,
        explanation=(f"{len(hits)} of the last {len(window)} task durations were at or above {warn:g} s "
                     f"(repeated delays; current {current:g} s). Limit is a simulation assumption."))


def _baseline_result(metric: str, reading: Reading, history: list, t: Thresholds) -> Optional[AnomalyResult]:
    value = reading.get(metric)
    if value is None:
        return None
    samples = [h.get(metric) for h in history if h.get(metric) is not None][-t.baseline_window:]
    if len(samples) < t.baseline_min_samples:
        return None
    mu = mean(samples)
    sd = max(pstdev(samples), 0.02 * abs(mu), 1e-9)  # floor avoids huge z-scores on flat signals
    z = (value - mu) / sd
    # Only increases are alarming for temperature, vibration and task duration; a drop is treated as recovery.
    if z < t.baseline_z or value - mu < t.baseline_min_relative_change * max(abs(mu), 1e-9):
        return None
    return AnomalyResult(
        metric=metric, observed_value=value, method="rolling-baseline", severity="WARNING",
        baseline_value=round(mu, 3), deviation=round(z, 2),
        explanation=(f"{metric} {value:g} is {z:.1f} standard deviations above its rolling baseline "
                     f"of {mu:.3g} (last {len(samples)} readings)."))


def evaluate(req: EvaluateRequest, t: Thresholds = DEFAULT) -> EvaluateResponse:
    reading = req.reading
    evaluated = [m for m in METRICS if reading.get(m) is not None]
    skipped = [m for m in METRICS if reading.get(m) is None]

    results = _threshold_results(reading, t)
    delay = _repeated_delay(reading, req.history, t)
    if delay:
        results.append(delay)

    flagged = {r.metric for r in results}
    for metric in _BASELINE_METRICS:
        if metric in flagged:
            continue  # a rule-based hit already explains this metric
        r = _baseline_result(metric, reading, req.history, t)
        if r:
            results.append(r)

    order = {m: i for i, m in enumerate(METRICS)}
    results.sort(key=lambda r: (0 if r.severity == "CRITICAL" else 1, order[r.metric], r.method))
    return EvaluateResponse(
        equipment_id=req.equipment_id, timestamp_utc=req.timestamp_utc, is_anomaly=bool(results), results=results,
        evaluated_metrics=evaluated, skipped_metrics=skipped, detector_version=DETECTOR_VERSION, note=NOTE)
