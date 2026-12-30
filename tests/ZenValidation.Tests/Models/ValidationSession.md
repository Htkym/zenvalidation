# Session ordering

A late failure must never replace a newer successful edit to the same field.
Run `spock check --exact tests/ZenValidation.Tests/Models/ValidationSession.spock` with Spock 0.21.0.

| Action | ValidationSession operation |
| --- | --- |
| start | Begin the first validation of an invalid field |
| edit | Begin validation of its corrected value |
| finish_new | Commit the successful result |
| finish_old | Try to commit an error with the first generation |

The model explores two generations on one field, with each completion occurring once. All paths terminate without fairness assumptions.
The mutant removes the generation guard. Its shortest failure follows start, edit, finish_new, finish_old.
SessionTests covers overlapping masks, model replacement, disposal and cancellation separately.
A canceled task throws before committing. A superseded field contributes no errors or committed bits.
