Cases.fs(4,12-4,33): Info IONIDE-014: Format string has no format specifiers, the printf-style function adds parsing overhead for nothing.
  fix Remove formatting overhead: (4,12-4,33) sprintf "<pre><code>" -> "<pre><code>"
Cases.fs(7,12-7,35): Info IONIDE-014: Format string has no format specifiers, the printf-style function adds parsing overhead for nothing.
  fix Remove formatting overhead: (7,12-7,35) sprintf ("<pre><code>") -> "<pre><code>"
Cases.fs(10,12-10,41): Info IONIDE-014: Format string has no format specifiers, the printf-style function adds parsing overhead for nothing.
  fix Remove formatting overhead: (10,12-10,41) sprintf """<pre class="x">""" -> """<pre class="x">"""
Cases.fs(13,12-13,30): Info IONIDE-014: Format string has no format specifiers, the printf-style function adds parsing overhead for nothing.
  fix Remove formatting overhead: (13,12-13,30) sprintf @"C:\temp" -> @"C:\temp"
Cases.fs(16,12-16,27): Info IONIDE-014: Format string has no format specifiers, the printf-style function adds parsing overhead for nothing.
  fix Remove formatting overhead: (16,12-16,27) sprintf "100%%" -> "100%"
Cases.fs(19,12-19,34): Info IONIDE-014: Format string has no format specifiers, the printf-style function adds parsing overhead for nothing.
  fix Remove formatting overhead: (19,12-19,34) Printf.sprintf "hello" -> "hello"
Cases.fs(22,21-22,37): Info IONIDE-014: Format string has no format specifiers, the printf-style function adds parsing overhead for nothing.
  fix Remove formatting overhead: (22,21-22,37) failwithf "boom" -> failwith "boom"
Cases.fs(25,4-25,19): Info IONIDE-014: Format string has no format specifiers, the printf-style function adds parsing overhead for nothing.
  fix Remove formatting overhead: (25,4-25,19) printfn "hello" -> stdout.WriteLine "hello"
Cases.fs(28,4-28,18): Info IONIDE-014: Format string has no format specifiers, the printf-style function adds parsing overhead for nothing.
  fix Remove formatting overhead: (28,4-28,18) printf "hello" -> stdout.Write "hello"
Cases.fs(31,4-31,20): Info IONIDE-014: Format string has no format specifiers, the printf-style function adds parsing overhead for nothing.
  fix Remove formatting overhead: (31,4-31,20) eprintfn "hello" -> stderr.WriteLine "hello"
Cases.fs(34,4-34,19): Info IONIDE-014: Format string has no format specifiers, the printf-style function adds parsing overhead for nothing.
  fix Remove formatting overhead: (34,4-34,19) eprintf "hello" -> stderr.Write "hello"
Cases.fs(38,4-38,22): Info IONIDE-014: Format string has no format specifiers, the printf-style function adds parsing overhead for nothing.
  fix Remove formatting overhead: (38,4-38,22) fprintf tw "hello" -> tw.Write "hello"
Cases.fs(42,4-42,23): Info IONIDE-014: Format string has no format specifiers, the printf-style function adds parsing overhead for nothing.
  fix Remove formatting overhead: (42,4-42,23) fprintfn tw "hello" -> tw.WriteLine "hello"
Cases.fs(46,4-46,29): Info IONIDE-014: Format string has no format specifiers, the printf-style function adds parsing overhead for nothing.
  fix Remove formatting overhead: (46,4-46,29) Printf.bprintf sb "hello" -> sb.Append "hello" |> ignore
Cases.fs(51,4-51,40): Info IONIDE-014: Format string has no format specifiers, the printf-style function adds parsing overhead for nothing.
  fix Remove formatting overhead: (51,4-51,40) Printf.bprintf state.Builder "hello" -> state.Builder.Append "hello" |> ignore
Cases.fs(56,4-56,27): Info IONIDE-014: Format string has no format specifiers, the printf-style function adds parsing overhead for nothing.
  fix Remove formatting overhead: (56,4-56,27) bprintf (mk ()) "hello" -> (mk ()).Append "hello" |> ignore
Cases.fs(61,8-61,26): Info IONIDE-014: Format string has no format specifiers, the printf-style function adds parsing overhead for nothing.
  fix Remove formatting overhead: (61,8-61,26) fprintf tw "hello" -> tw.Write "hello"
Cases.fs(73,8-73,27): Info IONIDE-014: Format string has no format specifiers, the printf-style function adds parsing overhead for nothing.
  fix Remove formatting overhead: (73,8-73,27) fprintfn tw "hello" -> tw.WriteLine "hello"
Cases.fs(85,8-85,33): Info IONIDE-014: Format string has no format specifiers, the printf-style function adds parsing overhead for nothing.
  fix Remove formatting overhead: (85,8-85,33) Printf.bprintf sb "hello" -> sb.Append "hello" |> ignore
Cases.fs(96,55-96,80): Info IONIDE-014: Format string has no format specifiers, the printf-style function adds parsing overhead for nothing.
  fix Remove formatting overhead: (96,55-96,80) Printf.bprintf sb "hello" -> sb.Append "hello" |> ignore
Cases.fs(130,12-130,37): Info IONIDE-014: Format string has no format specifiers, the printf-style function adds parsing overhead for nothing.
  fix Remove formatting overhead: (130,12-130,37) sprintf (("<pre><code>")) -> "<pre><code>"
