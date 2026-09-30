# SOP-003 Low battery and charging behaviour (DEMO document)

Scope: demonstration procedure for the WarehouseOps AI simulation. It is illustrative only.

## When it applies
A vehicle reports battery at or below the warning limit, drains faster than its peers, or does not gain charge while at the charging area.

## Investigation checklist
1. Confirm the reading is recent (check the telemetry timestamp) before acting on it.
2. Compare the drain rate with other vehicles doing similar work; a much faster drain suggests extra load, such as repeated stops or high temperature.
3. Check whether the vehicle is currently at the charging area and whether charge is increasing.
4. Check that the charging area is not congested by several vehicles waiting at once.
5. Record the charge trend in an incident comment.

## Guidance
- In this simulation batteries recharge automatically when they fall below a set level; a real site would follow the charging policy of its equipment supplier.
- Do not infer battery health from these readings. They are synthetic values.
