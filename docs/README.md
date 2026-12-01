# DeltaZulu.Forward — documentation

Estate-wide architectural policy, Constraints, the current target and planning are maintained in [DeltaZulu-OU/docs](https://github.com/DeltaZulu-OU/docs). Local documents describe source, interfaces and historical reasoning; they do not override Accepted Decisions.

| Looking for | Go to |
|---|---|
| Current target | [NRT pipeline](https://github.com/DeltaZulu-OU/docs/blob/master/architecture/NRT-PIPELINE.md) |
| Governing Decisions | [Decision index](https://github.com/DeltaZulu-OU/docs/blob/master/architecture/GOVERNING-DECISIONS.md) |
| Constraints and qualifications | [Constraints](https://github.com/DeltaZulu-OU/docs/tree/master/constraints) |
| Active work | [Consolidated roadmap](https://github.com/DeltaZulu-OU/docs/blob/master/roadmaps/CONSISTENCY-CORRECTNESS-ROADMAP.md) (C03, C05, C14) |
| Historical architecture | [Pipeline import](https://github.com/DeltaZulu-OU/docs/blob/master/architecture/PIPELINE.md) with [errata](https://github.com/DeltaZulu-OU/docs/blob/master/architecture/PIPELINE-ERRATA.md) |
| Historical ADRs | [Archive](https://github.com/DeltaZulu-OU/docs/tree/master/archive) |
| Dated verification evidence | [Reports](https://github.com/DeltaZulu-OU/docs/tree/master/reports) |

## Local scope

MessagePack typed batches remain the transport contract; no NDJSON fallback is authorized inside Forward. Tag 4 retains the existing round-trip text wire representation (seven fractional digits, explicit offset); the UTC carrier is DateTime and new writers emit +00:00. Readers parse explicitly offset-bearing timestamp values and preserve their UTC ticks as part of the current codec contract. [DEC-0039](https://github.com/DeltaZulu-OU/docs/blob/master/decisions/DEC-0039-pre-release-compatibility-policy.md) does not require historical wire, protocol or reader compatibility; qualify current peers. Batch and record CreatedAt remain DateTimeOffset metadata at zero offset after the codec boundary. Unspecified, ambiguous, invalid and out-of-range local DateTime inputs are rejected. Raw strings are not interpreted. See central CON-0001 and DEC-0003 for the contract and qualification scope; durable ACK/replay remain C05 work. Historical roadmap and old protocol observations are not release evidence. Agent owns its new persistence envelope and uses the tagged record codec; V0 has no legacy JSON migration requirement.

Only tested behavior is verified; a target architecture or historical report is not proof of current runtime conformance.
