// https://github.com/dotnet/fsharp/issues/20860
// An inline generic caller passes its own type parameters through to the SRTP call of a static
// extension member on a generic type; each instantiation must keep its runtime type.
module ExtensionMemberOnGenericTypeSRTPGenericCaller

open System

let check (label: string) (x: 'T) =
    let actual = (box x).GetType()

    if actual <> typeof<'T> then
        failwith $"{label}: static type {typeof<'T>}, runtime type {actual}"

type FSharpFunc<'Input, 'Output> with
    static member ToFunc(f: FSharpFunc<'Input[], 'Output>) =
        Func<obj, 'Input[], 'Output>(fun _ args -> f args)

type Helper =
    static member inline toInvocable(x: ^T) =
        ((^T or Helper): (static member ToFunc: ^T -> _) x)

let inline viaInline (f: 'a[] -> 'b) = Helper.toInvocable f

check "obj" (viaInline (fun (args: obj[]) -> args.Length))
check "int" (viaInline (fun (args: int[]) -> string args.Length))

printfn "ok"
