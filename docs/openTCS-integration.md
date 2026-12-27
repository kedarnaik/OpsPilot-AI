# openTCS integration status

**Status: NOT VERIFIED against a live kernel. The application currently runs in DEMO MODE.**

## What was checked
- This project contains no openTCS code. The adapter was written from the [openTCS](https://github.com/openTCS/opentcs) web API specification, **v8** (spec: `opentcs-documentation/src/docs/service-web-api-v8/openapi.yaml`, spec version 8.1.0, default port **55300**, base path `/v8`).
- Endpoints used by `OpenTcsAdapter` (all present in the spec): `POST /login` (cookie `JSESSIONID`), `GET /kernel/version` (`baselineVersion`), `GET /vehicles` (`name`, `state`, `currentPosition`), `GET /transportOrders` (`name`, `state`, `processingVehicle`).
- The kernel defaults file enables the web API (`servicewebapi.v8.enable = true`, bind port 55300).
- Response field shapes were taken from the spec, not from a live response. The adapter tolerates a reference being a string or an object with `name`.

## Blocker
The openTCS source compiles with `options.release = 21` (Gradle). Only JDK 11 and 17 are installed, so the kernel cannot be built or started. Installing JDK 21 (or letting Gradle download a toolchain) needs your approval.

## Not provided by openTCS
Motor temperature and vibration are not openTCS data; they will be synthetic (Day 2) and labelled `synthetic-telemetry`.

## To enable later
Set `Transport__Adapter=OpenTcs`, `OpenTcs__BaseUrl`, and (if the kernel requires login) `OpenTcs__Username/Password`; then check `GET /api/health`.
