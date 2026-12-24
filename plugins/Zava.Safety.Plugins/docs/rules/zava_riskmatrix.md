# Rules - zava_riskmatrix

### RMX-001 - The risk of a severity and likelihood pair comes from the risk matrix
Since: zava-triage-risk-rules (2026-12-22)

Given a severity and a likelihood, each between 1 and 5
When the risk is requested
Then the risk level and the due days are those of the zava_riskmatrix row with that severity and likelihood
Otherwise (a value outside 1 to 5, or no row for the pair) the request is refused with a clear message

Cases (each test carries its id as [Trait("Case", "<id>")]):
  - RMX-001/C1 Given the row S4 L3 = High, 14 days, When the risk of (4, 3) is requested, Then it is High and 14 days
  - RMX-001/C2 Given a severity of 0 or 6, When the risk is requested, Then it is refused with "Severity must be between 1 and 5"
  - RMX-001/C3 Given a likelihood of 0 or 6, When the risk is requested, Then it is refused with "Likelihood must be between 1 and 5"
  - RMX-001/C4 Given no row for (2, 2), When the risk of (2, 2) is requested, Then it is refused with a message naming the pair

Exceptions / assumptions:
  - Read as the calling user (OBS-001, CA-001, CA-002), except OBS-003, which reads it as SYSTEM; inactive rows are not
    filtered out
Affects: zava_observation, zava_correctiveaction

Implementation: RiskMatrixService.GetRisk
Tests: RiskMatrixServiceTests
