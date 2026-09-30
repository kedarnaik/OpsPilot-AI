"""FastAPI anomaly service. Bind to localhost only: uvicorn app.main:app --host 127.0.0.1 --port 8000"""
import asyncio
from dataclasses import asdict

from fastapi import FastAPI, HTTPException, Request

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


# Ollama runs one generation at a time. A second question would only queue behind the first and time out, so only one
# is accepted at once (single event loop: a plain flag is enough).
_question_running = False


@app.post("/copilot/ask", response_model=CopilotAnswer, response_model_by_alias=True)
async def copilot_ask(req: CopilotRequest, request: Request) -> CopilotAnswer:
    """Read-only: summarises the supplied evidence with a local model.

    503 Ollama unreachable or model missing; 504 Ollama running but too slow; 502 unusable model output;
    429 another question is still being answered. If the caller disconnects (Cancel, page closed), generation is stopped.
    """
    global _question_running
    if _question_running:
        raise HTTPException(status_code=429, detail="Another question is still being answered. Wait for it to finish, or cancel it first.")
    _question_running = True
    task = asyncio.create_task(copilot.ask_async(req))
    try:
        while True:
            done, _ = await asyncio.wait({task}, timeout=1.0)
            if done:
                break
            if await request.is_disconnected():
                task.cancel()   # closes the connection to Ollama, which then stops generating
                raise HTTPException(status_code=499, detail="Cancelled by the caller.")
        try:
            return task.result()
        except copilot.OllamaTimeout as ex:
            raise HTTPException(status_code=504, detail=str(ex)) from ex
        except copilot.OllamaUnavailable as ex:
            raise HTTPException(status_code=503, detail=str(ex)) from ex
        except copilot.InvalidModelOutput as ex:
            raise HTTPException(status_code=502, detail=str(ex)) from ex
    finally:
        if not task.done():
            task.cancel()
        await asyncio.gather(task, return_exceptions=True)   # let cancellation finish before accepting the next question
        _question_running = False
