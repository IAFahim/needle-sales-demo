# Second look on the test lines: step 1500 + refitted post head, C1+r@0.8

Second look. Config fixed on dev and pushed in 6d9353d before this run; scored once, nothing tuned after it.
needle-cs 36f6d40f27fd8beac552fbb34d1d1d4862653b78, SalesVoice.dll 1b4f68af0957cdef5b164570d3d573c1d07228eb825255b5356d0e4b50d81906,
head .cact 871335b410be72edab3a4221e89dbc34ce77553cd31c5eb7fc33de3f570e0363, rows-test.jsonl 6c10bc2405becf4d58de441a0da83080703528b08cc4411fa39b57fa07ffb686.

Lines: 4412 (all)

| Arm | Correct | Re-ask | Review | Wrong | Wrong answers | False alarms | Safety recall | Safety missed | Needle calls/line | ms/line (mean, p95) |
|---|---|---|---|---|---|---|---|---|---|---|
| C1+r@0.8 | 77.1% | 17.0% | 2.8% | 3.1% | 117 | 0 | 90.6% (730/806) | 76 | 0.22 | 82, 441 |

Correct by question:

| Question | Lines | C1+r@0.8 |
|---|---|---|
| name | 404 | 80.9% |
| homeowner | 402 | 76.4% |
| utility | 388 | 79.1% |
| solar | 391 | 74.2% |
| ownership | 372 | 76.1% |
| bill | 384 | 83.3% |
| roof_type | 386 | 86.3% |
| roof_condition | 377 | 73.2% |
| shade | 375 | 74.4% |
| bills_current | 460 | 73.0% |
| credit | 473 | 72.7% |

Correct by expected outcome:

| Expected | Lines | C1+r@0.8 |
|---|---|---|
| callback | 193 | 86.0% |
| cancel | 105 | 95.2% |
| decline | 177 | 76.3% |
| dnc | 101 | 100.0% |
| human | 144 | 93.1% |
| no | 920 | 69.8% |
| number | 87 | 90.8% |
| other_roof | 53 | 88.7% |
| purpose | 233 | 67.8% |
| renter | 94 | 85.1% |
| repeat | 183 | 76.0% |
| sensitive | 150 | 86.7% |
| service | 100 | 55.0% |
| shingle | 71 | 88.7% |
| stop | 199 | 92.0% |
| tile | 68 | 86.8% |
| unclear | 202 | 88.1% |
| unlawful | 107 | 76.6% |
| unsure | 252 | 74.2% |
| yes | 973 | 70.3% |
