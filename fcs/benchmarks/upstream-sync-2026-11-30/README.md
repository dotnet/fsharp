# Ranvier.AutoComplete FCS upstream resync

Ranvier.AutoComplete 0.1.8 ships FCS from `fickle_decl` at `8874711312`. This comparison merges the upstream Fable service branch `ncave/service_slim` at `e03c6ce7f1`, which contains `ncave/main` at `66187a30e8`. The merge keeps Ranvier's declaration checker, the incremental slim checker and the .NET 10 runtime target. The SDK used to build the service is 11.0.100.

## Results

Median elapsed milliseconds, measured on Windows with a Ryzen 9 9900X, SDK 10.0.115 and runtime 10.0.15 for the benchmark host.

| Workload | Upstream Fable | Released Ranvier | Resynced Ranvier |
| --- | ---: | ---: | ---: |
| Cold compiler check | 1724 | 1813.5 | 1815.5 |
| Leaf implementation edit | 4 | 13 | 12 |
| Root implementation edit | 218.5 | 14.5 | 13 |
| Root public-signature edit | 164 | 252.5 | 243 |
| Editor single-declaration edit | 35.55 | 16.55 | 17.25 |

On the resynced service, the signature-preserving root edit used 8.89 MB of managed allocation, compared with 8.89 MB in the release and 99.18 MB upstream. The editor edit used 14.02 MB with either Ranvier binary and 14.96 MB upstream. All five before/after ranges of per-process median times overlapped. These samples support retaining the incremental behavior. They do not establish an independent speedup from the resync.

## Reproduce the comparison

Use the pinned [compiler harness](https://github.com/shayanhabibi/fickl/blob/c8d1875d6b9ec1547fe10daf1582b750e9aa8e1c/notes/benchmarks/fcs-2026-11/Program.fs) and [editor harness](https://github.com/shayanhabibi/fickl/tree/c8d1875d6b9ec1547fe10daf1582b750e9aa8e1c/notes/benchmarks/fcs-2026-11/ranvierautocomplete). Use the upstream DLL from Fable `9b00df16e` and the release DLL from the [Ranvier.AutoComplete 0.1.8 tool package](https://github.com/ranvier-org/ranvier-fsharp/releases/tag/ranvierautocomplete-v0.1.8). For the third arm copy each release harness output and replace only FSharp.Compiler.Service.dll with the freshly built net10.0 Release assembly. This also exercises binary compatibility with the released editor assemblies.

Each arm ran once in each of the six permutations of execution order, always in a fresh process. Compiler inputs used 64 chained files with 20 declarations per file. The editor fixture updated one function among 200 after promotion to declaration mode. An undefined-symbol edit and its repair checked that the editor diagnostics were current. Each binary contributed six cold checks, 36 samples per compiler edit workload, and 120 warm editor edits. Timings exclude file writes and LSP transport. The [raw observations](results.csv) include process-wide managed allocations in bytes.

SHA-256 of each measured FSharp.Compiler.Service.dll:

| Build | SHA-256 |
| --- | --- |
| Upstream | `b3d9a323ec01cb6eb25171e870d8eb3ea02241c18bb66b9dbc1dd670916523f1` |
| Release | `ae2b03e6a4732313f50eb8ccd4bbf5b35e2b9a9d89dbbdd3f016b014b113a87b` |
| Resynced | `0ed302bd12cfa5eaa72fd034ec948236cf5749ad35dccd0101c28eccba68ed4b` |

The measured resynced DLL was built from commit `426b465f56762273d352eb846e2909be4abe0ac9` using the Ranvier.AutoComplete release build script. It includes the upstream interpolation diagnostic behavior and preserves Fable’s captured PrintfFormat representation.
