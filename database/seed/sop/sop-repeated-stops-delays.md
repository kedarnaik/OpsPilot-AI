# SOP-002 Repeated stops, retries and slow tasks (DEMO document)

Scope: demonstration procedure for the WarehouseOps AI simulation. It is illustrative only.

## When it applies
A vehicle shows a stop/retry count at or above the warning limit, several task durations above the delay limit, or is described as running slower than normal.

## Investigation checklist
1. Look at the pattern: did stops and task duration rise at the same time, or did one lead the other?
2. Check the transport orders assigned to the vehicle: long routes, blocked paths or waiting for a resource increase duration without a vehicle fault.
3. Check other vehicles in the same zone for the same pattern (points to layout or traffic, not one vehicle).
4. Check battery level: low charge can limit speed in some vehicle configurations.
5. Check motor temperature and vibration for signs of mechanical strain.
6. Add a comment to the incident describing what was ruled in or out.

## Guidance
- Repeated retries with normal temperature and vibration point first at route or traffic issues.
- Repeated retries with rising temperature or vibration point first at the vehicle itself.
- These are investigation hints, not confirmed causes.
