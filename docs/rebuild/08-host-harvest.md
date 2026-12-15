# Host harvest

## Reading rows after a crash (HOSTROWSFLAKE1)

On 2026-12-01 `A_host_killed_in_the_middle_of_a_run…` timed out once under the full solution's load.
The test restarted the Host and checked that the recovered run landed once. After 60 seconds the client reported
`daoris-host rows did not end`. The test passed alone in four seconds. What the rows client was waiting for was
never established. Trace that wait before attributing a repeat to load.

The report is in `53f0186:TASKS.md`. Commit `8cac085` removed the case from `tests/Daoris.Host.Tests/HostTests.cs`.
