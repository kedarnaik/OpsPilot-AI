"""FastAPI anomaly service. Bind to localhost only: uvicorn app.main:app --host 127.0.0.1 --port 8000"""
from dataclasses import asdict

from fastapi import FastAPI, HTTPException

from . import anomaly, copilot
from .schemas import CopilotAnswer, CopilotRequest, EvaluateRequest, EvaluateResponse

app = FastAPI(title="WarehouseOps anomaly service", version=anomaly.DETECTOR_VERSION)


@app.get("/health")
def health() -> dict:
    return {"status": "ok", "detectorVersion": anomaly.DETECTOR_VERSION}


@app.get("/anomalies/config")
def config() -> dict:
    """The active simulation-assumption thresholds (for transparency in the demo)."""
    return {"note": anomaly.NOTE, "thresholds": asdict(anomaly.DEFAULT)}


@app.post("/anomalies/evaluate", response_model=EvaluateResponse, response_model_by_alias=True)
def evaluate(req: EvaluateRequest) -> EvaluateResponse:
    if all(req.reading.get(m) is None for m in ("motorTemperatureC", "batteryPercent", "vibrationIndex",
                                                 "taskDurationSeconds", "stopRetryCount")):
        raise HTTPException(status_code=422, detail="reading must contain at least one metric")
    return anomaly.evaluate(req)


@app.get("/copilot/status")
def copilot_status() -> dict:
    return copilot.status()


@app.post("/copilot/ask", response_model=CopilotAnswer, response_model_by_alias=True)
def copilot_ask(req: CopilotRequest) -> CopilotAnswer:
    """Read-only: summarises the supplied evidence with a local model. 503 if the AI is unavailable, 502 if its output is unusable."""
    try:
        return copilot.ask(req)
    except copilot.OllamaUnavailable as ex:
        raise HTTPException(status_code=503, detail=f"AI service unavailable: {ex}") from ex
    except copilot.InvalidModelOutput as ex:
        raise HTTPException(status_code=502, detail=str(ex)) from ex
