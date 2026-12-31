#!/usr/bin/env python3
"""Compare two Release fsc builds compiling FSharp.Compiler.Service (netstandard2.0) on Linux.

Runs are interleaved in seeded random order after one warm-up per compiler, so machine drift
affects both arms alike. Pass the same directory twice for an A/A noise check.

    python3 eng/scripts/compiler-self-profile.py BASELINE_FSC_DIR CANDIDATE_FSC_DIR [--pairs N]
"""
import argparse
import os
import random
import statistics
import subprocess
import sys
import time
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]
PROJECT = ROOT / "src" / "Compiler" / "FSharp.Compiler.Service.fsproj"


def dotnet():
    local = ROOT / ".dotnet" / "dotnet"
    return str(local) if local.exists() else "dotnet"


def build_command(fsc):
    return [dotnet(), "build", str(PROJECT), "-c", "Release", "-f", "netstandard2.0",
            "--no-restore", "--no-dependencies", "--no-incremental", "-nodeReuse:false",
            "-nologo", "-v:q", "-p:UseSharedCompilation=false", "-p:BuildNoRealsig=true",
            # Fsc appends DotnetFscCompilerPath verbatim, so keep it quoted as Microsoft.FSharp.NetSdk.props does.
            f"-p:DotnetFscCompilerPath=%22{fsc}%22", f"-p:Fsc_DotNET_DotnetFscCompilerPath={fsc}"]


def compile_once(fsc_dir):
    fsc = Path(fsc_dir).resolve() / "fsc.dll"
    if not fsc.is_file():
        sys.exit(f"{fsc} not found")
    command = build_command(fsc)
    started = time.monotonic()
    process = subprocess.Popen(command, stdout=subprocess.DEVNULL)
    # wait4 reports the peak RSS of the build including the fsc process it waited for.
    _, status, usage = os.wait4(process.pid, 0)
    process.returncode = os.waitstatus_to_exitcode(status)
    if process.returncode != 0:
        sys.exit(f"Compilation with {fsc} failed; rerun without -v:q to see errors: {' '.join(command)}")
    return time.monotonic() - started, usage.ru_maxrss / 1024


def main():
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    parser.add_argument("baseline")
    parser.add_argument("candidate")
    parser.add_argument("--pairs", type=int, default=3)
    parser.add_argument("--seed", type=int, default=910)
    args = parser.parse_args()

    arms = {"baseline": args.baseline, "candidate": args.candidate}
    print("workload:", " ".join(build_command("<fsc.dll>")), flush=True)
    for name in arms:
        print(f"warm-up {name}: {compile_once(arms[name])[0]:.1f} s", flush=True)

    order = random.Random(args.seed)
    samples = {name: [] for name in arms}
    for pair in range(args.pairs):
        for name in order.sample(list(arms), 2):
            elapsed, rss = compile_once(arms[name])
            samples[name].append((elapsed, rss))
            print(f"pair {pair + 1} {name}: {elapsed:.1f} s, peak RSS {rss:.0f} MiB", flush=True)

    medians = {name: [statistics.median(s[i] for s in samples[name]) for i in (0, 1)] for name in arms}
    for name, (elapsed, rss) in medians.items():
        print(f"median {name}: {elapsed:.1f} s, peak RSS {rss:.0f} MiB")
    for i, metric in enumerate(("elapsed", "peak RSS")):
        change = 100 * (medians["candidate"][i] / medians["baseline"][i] - 1)
        paired = [100 * (c[i] / b[i] - 1) for b, c in zip(samples["baseline"], samples["candidate"])]
        print(f"candidate vs baseline {metric}: {change:+.1f}% median, pairs "
              f"{' '.join(f'{p:+.1f}%' for p in paired)}, noise {max(abs(p) for p in paired):.1f}%")


if __name__ == "__main__":
    main()
