namespace Microsoft.Data.Sqlite

type SqliteConnection() = class end

namespace StringThing.FSharp

open System
open System.Runtime.CompilerServices

type SqlStatement<'T>() =
    static member op_Implicit(_: SqlStatement<'T>): FormattableString =
        FormattableStringFactory.Create("", [||])

type SqlFragment<'T>() =
    static member op_Implicit(_: SqlFragment<'T>): FormattableString =
        FormattableStringFactory.Create("", [||])

type RowReader<'T> = RowReader of (unit -> 'T)

module Row =
    let int64 (_: string): RowReader<int64> = RowReader(fun () -> 0L)
    let string (_: string): RowReader<string> = RowReader(fun () -> "")

type RowBuilder() =
    member _.Return(value) = RowReader(fun () -> value)
    member _.Bind(RowReader read, next) = next (read())
    member _.MergeSources(RowReader first, RowReader second) = RowReader(fun () -> first(), second())

[<AutoOpen>]
module RowBuilders =
    let row = RowBuilder()

namespace StringThing.FSharp.Sqlite

open System
open Microsoft.Data.Sqlite
open StringThing.FSharp

type SqliteStatement = SqlStatement<obj>
type SqliteFragment = SqlFragment<obj>

module Sqlite =
    let statement (_: FormattableString) = SqliteStatement()
    let fragment (_: FormattableString) = SqliteFragment()
    let unsafe (_: string): obj = obj()
    let inList (_: 'T list): obj = obj()

[<AutoOpen>]
module ConnectionExtensions =
    type SqliteConnection with
        member _.QueryStringSingle(_: RowReader<'T>) (_: FormattableString): 'T = Unchecked.defaultof<_>
        member _.QueryString(_: RowReader<'T>) (_: FormattableString): 'T list = []
        member _.ExecuteString(_: FormattableString) = 0
