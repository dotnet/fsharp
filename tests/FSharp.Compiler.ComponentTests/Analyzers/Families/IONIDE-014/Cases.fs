module IONIDE_014Cases

module ``sprintf with plain string`` =
    let a = sprintf "<pre><code>"

module ``sprintf with parenthesized string`` =
    let a = sprintf ("<pre><code>")

module ``sprintf with triple quoted string keeps the quotes`` =
    let a = sprintf """<pre class="x">"""

module ``sprintf with verbatim string keeps the prefix`` =
    let a = sprintf @"C:\temp"

module ``escaped percent is unescaped in the fix`` =
    let a = sprintf "100%%"

module ``qualified sprintf`` =
    let a = Printf.sprintf "hello"

module ``failwithf becomes failwith`` =
    let a () : int = failwithf "boom"

module ``printfn becomes stdout_WriteLine`` =
    printfn "hello"

module ``printf becomes stdout_Write`` =
    printf "hello"

module ``eprintfn becomes stderr_WriteLine`` =
    eprintfn "hello"

module ``eprintf becomes stderr_Write`` =
    eprintf "hello"

module ``fprintf becomes Write on the writer`` =
    let tw = System.IO.TextWriter.Null
    fprintf tw "hello"

module ``fprintfn becomes WriteLine on the writer`` =
    let tw = System.IO.TextWriter.Null
    fprintfn tw "hello"

module ``bprintf becomes Append on the builder`` =
    let sb = System.Text.StringBuilder()
    Printf.bprintf sb "hello"

module ``qualified bprintf with long ident receiver`` =
    type State = { Builder: System.Text.StringBuilder }
    let state = { Builder = System.Text.StringBuilder() }
    Printf.bprintf state.Builder "hello"

module ``bprintf with complex receiver is wrapped in parentheses`` =
    open Printf
    let mk () = System.Text.StringBuilder()
    bprintf (mk ()) "hello"

module ``fprintf before and after`` =

    let write (tw: System.IO.TextWriter) =
        fprintf tw "hello"
        fprintf tw "%s" "world"

module ``fprintf before and after fixed`` =

    let write (tw: System.IO.TextWriter) =
        tw.Write "hello"
        fprintf tw "%s" "world"

module ``fprintfn before and after`` =

    let write (tw: System.IO.TextWriter) =
        fprintfn tw "hello"
        fprintfn tw "%s" "world"

module ``fprintfn before and after fixed`` =

    let write (tw: System.IO.TextWriter) =
        tw.WriteLine "hello"
        fprintfn tw "%s" "world"

module ``bprintf before and after`` =

    let build (sb: System.Text.StringBuilder) =
        Printf.bprintf sb "hello"
        Printf.bprintf sb "%s" "world"

module ``bprintf before and after fixed`` =

    let build (sb: System.Text.StringBuilder) =
        sb.Append "hello" |> ignore
        Printf.bprintf sb "%s" "world"

module ``bprintf as last expression before and after`` =

    let build (sb: System.Text.StringBuilder) : unit = Printf.bprintf sb "hello"

module ``bprintf as last expression before and after fixed`` =

    let build (sb: System.Text.StringBuilder) : unit = sb.Append "hello" |> ignore

module ``fprintf with format specifier does not trigger`` =
    let tw = System.IO.TextWriter.Null
    fprintf tw "hello %s" "world"

module ``user defined bprintf does not trigger`` =
    let bprintf (sb: System.Text.StringBuilder) (s: string) = ()
    let sb = System.Text.StringBuilder()
    bprintf sb "hello"

module ``format specifier does not trigger`` =
    let a = sprintf "language-%s" "fsharp"

module ``partially applied format specifier does not trigger`` =
    let a = sprintf "language-%s"

module ``interpolated string does not trigger`` =
    let x = 1
    let a = sprintf $"value {x}"

module ``user defined sprintf does not trigger`` =
    let sprintf (s: string) = s
    let a = sprintf "hello"

module ``non literal format does not trigger`` =
    let fmt = Printf.StringFormat<string> "hello"
    let a = sprintf fmt

module ``sprintf with double parenthesized string`` =
    let a = sprintf (("<pre><code>"))
