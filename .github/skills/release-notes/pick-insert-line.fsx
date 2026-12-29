// Picks a RANDOM insertion point within a release-notes section.
//
// Why: every PR used to prepend its bullet at the top of "### Fixed", so two
// concurrent PRs always touched the same lines and merge-conflicted. Inserting
// at a random line within the section instead spreads edits out, dropping the
// pairwise conflict rate from ~100% to ~0-2%.
//
// Usage (run from anywhere in the repo):
//   dotnet fsi .github/skills/release-notes/pick-insert-line.fsx --sink FSharp.Compiler.Service --section Fixed
//   dotnet fsi .github/skills/release-notes/pick-insert-line.fsx --file docs/release-notes/.FSharp.Core/11.0.100.md --section Added
//
// --sink auto-selects the NEWEST version file on disk, which can diverge from the
// version the repo variable VNEXT points at (e.g. on servicing branches). When the
// target version is known (it is in the skill flow), prefer passing --file with the
// VNEXT-derived path so the bullet always lands in the intended file.
//
// It prints an anchor line (number + verbatim content) and whether to insert ABOVE or
// BELOW it. Use the printed line as the edit anchor and place your bullet accordingly.

open System
open System.IO
open System.Net.Http
open System.Text.Json
open System.Threading.Tasks

let args = Environment.GetCommandLineArgs() |> List.ofArray

let getArg name =
    let rec find =
        function
        | a :: b :: _ when a = name -> Some b
        | _ :: rest -> find rest
        | [] -> None

    find args

let sink = getArg "--sink"
let fileArg = getArg "--file"
let section = (getArg "--section" |> Option.defaultValue "Fixed").Trim()

let repoRoot =
    Path.GetFullPath(Path.Combine(__SOURCE_DIRECTORY__, "..", "..", ".."))

let resolveFile () =
    match fileArg with
    | Some f -> Path.GetFullPath f
    | None ->
        match sink with
        | None -> failwith "Provide --file <path> or --sink <Name> (e.g. FSharp.Compiler.Service)."
        | Some s ->
            let dir = Path.Combine(repoRoot, "docs", "release-notes", "." + s)

            if not (Directory.Exists dir) then
                failwithf "Sink folder not found: %s" dir

            match s with
            | "Language" -> Path.Combine(dir, "preview.md")
            | _ ->
                // Newest version-like file: parse name into ints; non-ints (e.g. "vNext") sort highest.
                let versionKey (p: string) =
                    Path.GetFileNameWithoutExtension(p).Split('.')
                    |> Array.map (fun x ->
                        match Int32.TryParse x with
                        | true, v -> v
                        | _ -> Int32.MaxValue)
                    |> List.ofArray

                let chosen =
                    Directory.GetFiles(dir, "*.md") |> Array.sortBy versionKey |> Array.last

                // This is the newest file ON DISK, which may not match the VNEXT-targeted
                // version. Surface it (on stderr, so stdout stays the clean anchor output)
                // so a mismatch is noticed; pass --file to override.
                eprintfn
                    "note: --sink auto-selected newest on-disk file '%s'. If VNEXT targets another version, pass --file."
                    (Path.GetFileName chosen)

                chosen

let file = resolveFile ()

if not (File.Exists file) then
    failwithf "File not found: %s" file

let lines = File.ReadAllLines file

let rel =
    if file.StartsWith(repoRoot, StringComparison.Ordinal) then
        Path.GetRelativePath(repoRoot, file)
    else
        file

// A token from the environment, else from a signed-in GitHub CLI.
let githubToken () =
    let fromGh () =
        try
            let psi = Diagnostics.ProcessStartInfo("gh", "auth token", RedirectStandardOutput = true, RedirectStandardError = true)
            use p = Diagnostics.Process.Start psi
            let out = p.StandardOutput.ReadToEnd().Trim()
            p.WaitForExit()
            if p.ExitCode = 0 && out <> "" then Some out else None
        with _ -> None

    [ "GITHUB_TOKEN"; "GH_TOKEN" ]
    |> List.tryPick (Environment.GetEnvironmentVariable >> Option.ofObj)
    |> Option.orElseWith fromGh

// Verbatim lines that open PRs change next to (or remove) in this file; a bullet beside one would conflict.
let busyLines (path: string) : Set<string> =
    match githubToken () with
    | None ->
        eprintfn "note: no GITHUB_TOKEN set and no signed-in gh, so open PRs were not checked; picking a random line. To check them: run gh auth login, or export GITHUB_TOKEN with a token from https://github.com/settings/tokens (no scopes needed)."
        Set.empty
    | Some token ->
        use http = new HttpClient(Timeout = TimeSpan.FromSeconds 30.0)
        http.DefaultRequestHeaders.UserAgent.ParseAdd "dotnet-fsharp-release-notes-helper"
        http.DefaultRequestHeaders.Authorization <- Headers.AuthenticationHeaderValue("Bearer", token)
        let get (url: string) =
            task {
                use! resp = http.GetAsync((Environment.GetEnvironmentVariable "GITHUB_API_URL" |> Option.ofObj |> Option.defaultValue "https://api.github.com") + "/repos/dotnet/fsharp/" + url)
                match int resp.StatusCode with
                | 401 -> failwith "the GitHub token was rejected (401); refresh GITHUB_TOKEN or run gh auth login"
                | _ -> resp.EnsureSuccessStatusCode() |> ignore
                let! body = resp.Content.ReadAsStringAsync()
                return JsonDocument.Parse(body).RootElement
            }

        let changedNextTo (patch: string) =
            let ls = patch.Split '\n'
            let isChange j = j >= 0 && j < ls.Length && (ls[j].StartsWith "+" || ls[j].StartsWith "-")
            [ for i in 0 .. ls.Length - 1 do
                  if ls[i].StartsWith "-" || (ls[i].StartsWith " " && (isChange (i - 1) || isChange (i + 1))) then
                      yield ls[i].Substring(1).Trim() ]

        try
            let rec openPrs page =
                let prs = [ for pr in (get (sprintf "pulls?state=open&per_page=100&page=%d" page)).Result.EnumerateArray() -> pr.GetProperty("number").GetInt32() ]
                if prs.Length < 100 then prs else prs @ openPrs (page + 1)

            let busy =
                openPrs 1
                |> List.chunkBySize 20 // 20 requests at a time keeps clear of GitHub's secondary rate limits
                |> List.collect (fun prs -> List.ofArray (Task.WhenAll([ for n in prs -> get (sprintf "pulls/%d/files?per_page=100" n) ]).Result))
                |> List.collect (fun files -> [ for f in files.EnumerateArray() do if f.GetProperty("filename").GetString() = path then yield! changedNextTo (f.GetProperty("patch").GetString()) ])
                |> List.filter (String.IsNullOrEmpty >> not) // blank lines separate every section
                |> Set.ofList

            eprintfn "note: %d lines in %s are next to open PRs' changes; avoiding them." busy.Count path
            busy
        with ex ->
            eprintfn "note: open-PR check failed: %s. Picking a random line." (ex.GetBaseException().Message.TrimEnd('.'))
            Set.empty

let isHeader (l: string) = l.TrimStart().StartsWith("### ")

let headerMatches (l: string) =
    let t = l.Trim()
    t.StartsWith("### ")
    && t.Substring(4).Trim().Equals(section, StringComparison.OrdinalIgnoreCase)

match lines |> Array.tryFindIndex headerMatches with
| None ->
    printfn "Section '### %s' not found in %s." section rel
    printfn "Add the '### %s' section (Keep A Changelog) and put your bullet under it." section
    exit 0
| Some h ->
    let sectionEnd =
        seq { h + 1 .. lines.Length - 1 }
        |> Seq.tryFind (fun i -> isHeader lines.[i])
        |> Option.defaultValue lines.Length

    let bulletIdxs =
        [ for i in h + 1 .. sectionEnd - 1 do
              if lines.[i].TrimStart().StartsWith("* ") then
                  yield i ]

    // Candidate insertion points, each a (non-blank anchor line, side) pair. Anchoring
    // only on non-blank lines (the header or an existing bullet) keeps the edit anchor
    // unique. Offering BOTH sides of every bullet plus the header means even a 0-1 bullet
    // section yields several distinct positions, so two concurrent PRs rarely pick the
    // same spot. Dedup by the resulting gap so we never present two options that land in
    // the same place (which would still merge-conflict).
    let candidates =
        [ yield h, "below"
          for b in bulletIdxs do
              yield b, "above"
              yield b, "below" ]
        |> List.distinctBy (fun (idx, side) -> if side = "above" then idx else idx + 1)

    // Prefer spots whose neighbours are not busy; if there are none, any candidate will do.
    let gap (idx, side) = if side = "above" then idx else idx + 1
    let busy = busyLines (rel.Replace('\\', '/'))
    let isBusy i = lines |> Array.tryItem i |> Option.exists (fun l -> busy.Contains(l.Trim()))
    let clear = candidates |> List.filter (fun c -> not (isBusy (gap c - 1) || isBusy (gap c)))
    let pool = if clear.IsEmpty then candidates else clear

    let anchorIdx, side = pool.[Random().Next(pool.Length)]
    printfn "Insert your new bullet %s this line in %s:" (side.ToUpperInvariant()) rel
    printn ""
    printfn "  line %d: %s" (anchorIdx + 1) lines.[anchorIdx]
    printn ""

    if side = "above" then
        printfn "Use that exact line as the edit anchor: old_str = the line; new_str = <your bullet>\\n<the line>."
    else
        printfn "Use that exact line as the edit anchor: old_str = the line; new_str = <the line>\\n<your bullet>."

    printfn "(Random position within '### %s' — avoids the top-of-section merge conflicts.)" section
