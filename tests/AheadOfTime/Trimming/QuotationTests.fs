/// Quotations whose members are only reachable through the quotation; shared by the trimming and NativeAOT tests.
module QuotationTests

open Microsoft.FSharp.Quotations
open Microsoft.FSharp.Quotations.Patterns

module Targets =
    let f (x: int) = x + 1
    let value = System.Environment.ProcessorCount
    let mutable counter = 0

    type Target() =
        let mutable p = 0
        [<DefaultValue>] val mutable Field: int
        static member F(x: int) = x + 1
        static member G(x: int) = x
        [<System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)>]
        static member G(x: string) = x
        static member H<'T>(x: 'T) = x
        member _.M(x: int) = x + 1
        abstract V: int -> int
        default _.V x = x
        member _.P with get () = p and set v = p <- v
        member _.Item with get (i: int) = i

    [<Struct>]
    type S(x: int) =
        member _.X = x

    type Gen<'T>() =
        member _.Id(x: 'T) = x

    type ExplicitField =
        val X: int
        new(x) = { X = x }

    type R = { A: int; mutable B: string }
    type GenR<'T> = { Item: 'T }

    type U =
        | Case1 of int
        | Case2 of string * int
        | Case3

    type SingleCase = SingleCase of int

    [<DefaultAugmentation(false)>]
    type NoHelpers =
        | NoHelpersA of int
        | NoHelpersB

    [<DefaultAugmentation(false)>]
    type NoHelpersMatched =
        | NoHelpersMatchedA of int
        | NoHelpersMatchedB

    [<Struct; DefaultAugmentation(false)>]
    type StructNoHelpers =
        | StructNoHelpersA of a: int
        | StructNoHelpersB

    [<CompilationRepresentation(CompilationRepresentationFlags.UseNullAsTrueValue); DefaultAugmentation(false)>]
    type NullNoHelpers =
        | NullNoHelpersA
        | NullNoHelpersB of int

    [<CompilationRepresentation(CompilationRepresentationFlags.UseNullAsTrueValue); DefaultAugmentation(false)>]
    type NullNoHelpersNullary =
        | NullNoHelpersNullaryA
        | NullNoHelpersNullaryB of int

    exception E of int
    exception MyException of string
    exception AliasException = QuotationLibrary.Library.CustomException

    let inline add (a: ^T) (b: ^T) : ^T = a + b

    type ReflectedUnion =
        | ReflectedCase1 of int
        | ReflectedCase2

    type ReflectedRecord = { RA: int }

    [<ReflectedDefinition>]
    let reflectedMatch u r = (match u with ReflectedCase1 x -> x | ReflectedCase2 -> 0) + r.RA

    // Nothing references these, but their entries share the resource with reflectedMatch
    [<System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)>]
    let unusedHelper (x: int) = x * 2

    [<ReflectedDefinition>]
    let reflectedUnused (x: int) = unusedHelper x + 1

    type ReflectedStaticUnion =
        | ReflectedStaticCase1 of int
        | ReflectedStaticCase2

    [<ReflectedDefinition>]
    type ReflectedStatic() =
        static do (fun u -> match u with ReflectedStaticCase1 x -> x | ReflectedStaticCase2 -> 0) ReflectedStaticCase2 |> ignore

open Targets

let spliced<'T> (x: 'T) = <@@ Target.H x @@>

let private quotations : (string * (unit -> Expr)) list =
    [ "overload", (fun () ->
        match <@@ Target.G 1 @@> with
        | Call(_, mi, _) as e when mi.GetParameters().[0].ParameterType = typeof<int> -> e
        | e -> failwith $"bound the wrong overload: %A{e}")
      "module function", (fun () -> <@@ f 42 @@>)
      "static member", (fun () -> <@@ Target.F 42 @@>)
      "instance member and constructor", (fun () -> <@@ Target().M 1 @@>)
      "virtual member", (fun () -> <@@ Target().V 1 @@>)
      "struct constructor", (fun () -> <@@ S(1) @@>)
      "property getter", (fun () -> <@@ Target().P @@>)
      "property setter", (fun () -> <@@ Target().P <- 1 @@>)
      "indexer", (fun () -> <@@ Target().[1] @@>)
      "field", (fun () -> <@@ Target().Field @@>)
      "property-backed field", (fun () -> <@@ fun (x: ExplicitField) -> x.X @@>)
      "module value", (fun () -> <@@ value @@>)
      "mutable module value", (fun () -> <@@ counter <- 1 @@>)
      "generic method", (fun () -> <@@ Target.H 1 @@>)
      "generic type", (fun () -> <@@ Gen<int>().Id 1 @@>)
      "type splice", (fun () -> spliced 1)
      "inline SRTP", (fun () -> <@@ add 20 22 @@>)
      "record construction", (fun () -> <@@ { A = 1; B = "" } @@>)
      "record field", (fun () -> <@@ fun (r: R) -> r.A @@>)
      "mutable record field set", (fun () -> <@@ fun (r: R) -> r.B <- "b" @@>)
      "generic record", (fun () -> <@@ fun (r: GenR<int>) -> r.Item @@>)
      "anonymous record", (fun () -> <@@ {| Name = 1 |}.Name @@>)
      "union case", (fun () -> <@@ Case2("x", 1) @@>)
      "nullary union case", (fun () -> <@@ Case3 @@>)
      "single-case union field", (fun () -> <@@ fun (SingleCase x) -> x @@>)
      "union match", (fun () -> <@@ fun u -> match u with Case1 x -> x | _ -> 0 @@>)
      "union case without helpers", (fun () -> <@@ NoHelpersA 1 @@>)
      "union match without helpers", (fun () -> <@@ fun u -> match u with NoHelpersMatchedA x -> x | NoHelpersMatchedB -> 0 @@>)
      "struct nullary union case without helpers", (fun () -> <@@ StructNoHelpersB @@>)
      "UseNullAsTrueValue union case without helpers", (fun () -> <@@ NullNoHelpersB 1 @@>)
      "null union case without helpers", (fun () -> <@@ NullNoHelpersNullaryA @@>)
      "older compiler struct nullary union case without helpers", (fun () -> <@@ OldCompilerQuotationLibrary.Library.StructNoHelpersB @@>)
      "older compiler union case without helpers", (fun () -> <@@ OldCompilerQuotationLibrary.Library.NoHelpersB @@>)
      "option Some", (fun () -> <@@ Some 1 @@>)
      "option None", (fun () -> <@@ (None: int option) @@>)
      "option match", (fun () -> <@@ fun (o: int option) -> match o with Some x -> x | None -> 0 @@>)
      "list construction", (fun () -> <@@ [ 1 ] @@>)
      "list match", (fun () -> <@@ fun (l: int list) -> match l with x :: _ -> x | [] -> 0 @@>)
      "reflected definition", (fun () ->
        match <@@ reflectedMatch @@> with
        | Lambda(_, Lambda(_, Call(_, mi, _))) -> (Expr.TryGetReflectedDefinition mi).Value
        | e -> failwith $"unexpected quotation: %A{e}")
      "reflected static constructor", (fun () ->
        ReflectedStatic() |> ignore
        (Expr.TryGetReflectedDefinition typeof<ReflectedStatic>.TypeInitializer).Value)
      "exception constructor", (fun () -> <@@ MyException "x" @@>)
      "exception alias", (fun () -> <@@ AliasException @@>)
      "exception field", (fun () -> <@@ fun (e: exn) -> match e with E x -> x | _ -> 0 @@>)
      "FSharp.Core inline SRTP", (fun () -> <@@ List.sum [ 1; 2 ] @@>)
      "FSharp.Core", (fun () -> <@@ List.map id [ 1 ] @@>)
      "BCL", (fun () -> <@@ System.Math.Max(1, 2) @@>)
      "other assembly", (fun () -> <@@ QuotationLibrary.Library.twice 21 @@>)
      "other assembly generic", (fun () -> <@@ QuotationLibrary.Library.pair "x" @@>)
      "other assembly record", (fun () -> <@@ fun (r: QuotationLibrary.Library.LibRecord) -> r.Value @@>) ]

/// Constructs every quotation except the excluded ones and returns the failures
let run (excluded: string list) =
    // Only G(string) is called directly, so the quotation must still bind G(int) after trimming.
    [ if Target.G "s" <> "s" then
          "direct overload call"
      for name in excluded do
          if not (List.exists (fst >> (=) name) quotations) then
              $"excluded quotation {name} does not exist"
      for name, quotation in quotations do
          if not (List.contains name excluded) then
              match (try quotation () |> ignore; None with e -> Some e.Message) with
              | Some message -> $"quotation {name}: {message}"
              | None -> () ]