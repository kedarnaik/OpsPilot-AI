"""Request/response contracts for the anomaly service (JSON uses camelCase)."""
import math
from datetime import datetime
from typing import Literal

from pydantic import BaseModel, ConfigDict, Field, field_validator
from pydantic.alias_generators import to_camel

METRICS = (
    "motorTemperatureC",
    "batteryPercent",
    "vibrationIndex",
    "taskDurationSeconds",
    "stopRetryCount",
)

# Plausibility ranges: reject garbage. These are NOT alarm thresholds.
PLAUSIBLE = {
    "motorTemperatureC": (-20.0, 200.0),
    "batteryPercent": (0.0, 100.0),
    "vibrationIndex": (0.0, 10.0),
    "taskDurationSeconds": (0.0, 86_400.0),
    "stopRetryCount": (0.0, 1_000.0),
}


class CamelModel(BaseModel):
    model_config = ConfigDict(alias_generator=to_camel, populate_by_name=True, extra="forbid")


class Reading(CamelModel):
    """One telemetry sample. Any metric may be missing (None); present values must be finite and plausible."""

    motor_temperature_c: float | None = None
    battery_percent: float | None = None
    vibration_index: float | None = None
    task_duration_seconds: float | None = None
    stop_retry_count: float | None = None

    @field_validator("*")
    @classmethod
    def _check(cls, v, info):
        if v is None or not isinstance(v, (int, float)):
            return v
        if not math.isfinite(v):
            raise ValueError("must be a finite number")
        lo, hi = PLAUSIBLE[to_camel(info.field_name)]
        if not lo <= v <= hi:
            raise ValueError(f"must be between {lo} and {hi}")
        return v

    def get(self, metric: str) -> float | None:
        return getattr(self, _snake(metric))


def _snake(name: str) -> str:
    out = []
    for ch in name:
        out.append("_" + ch.lower() if ch.isupper() else ch)
    return "".join(out)


class HistoricalReading(Reading):
    timestamp_utc: datetime | None = None


class EvaluateRequest(CamelModel):
    equipment_id: str = Field(min_length=1, max_length=64)
    timestamp_utc: datetime | None = None
    reading: Reading
    # Prior readings, oldest first, NOT including `reading`. Used for the rolling baseline and delay checks.
    history: list[HistoricalReading] = Field(default_factory=list, max_length=200)


Severity = Literal["WARNING", "CRITICAL"]
Method = Literal["threshold", "repeated-delay", "rolling-baseline"]


class AnomalyResult(CamelModel):
    metric: str
    observed_value: float
    method: Method
    severity: Severity
    threshold_value: float | None = None
    baseline_value: float | None = None
    deviation: float | None = Field(default=None, description="Z-score for rolling-baseline results")
    explanation: str


class EvaluateResponse(CamelModel):
    equipment_id: str
    timestamp_utc: datetime | None = None
    is_anomaly: bool
    results: list[AnomalyResult]
    evaluated_metrics: list[str]
    skipped_metrics: list[str]
    detector_version: str
    note: str


# ---- copilot contracts ----
class EvidenceItem(CamelModel):
    id: str = Field(min_length=1, max_length=80)
    type: str = Field(min_length=1, max_length=20)
    text: str = Field(max_length=4000)


class CopilotRequest(CamelModel):
    question: str = Field(min_length=1, max_length=500)
    equipment_id: str | None = Field(default=None, max_length=64)
    incident_id: int | None = None
    evidence: list[EvidenceItem] = Field(default_factory=list, max_length=60)


class CopilotAnswer(CamelModel):
    summary: str
    observations: list[str]
    possible_causes: list[str]
    recommended_investigations: list[str]
    evidence_references: list[str]
    limitations: list[str]
    model: str
