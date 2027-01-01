module StringThingCases

#nowarn "3391"
open System
open Microsoft.Data.Sqlite
open StringThing.FSharp
open StringThing.FSharp.Sqlite

type User = { Id: int64; Name: string }

let userRow : RowReader<User> =
    row {
        let! id = Row.int64 "id"
        and! name = Row.string "name"
        return { Id = id; Name = name }
    }

let connection : SqliteConnection = Unchecked.defaultof<_>

#line 3 "Cases01.fs"
module ``ST-FS-003_ inline ___ at call site is allowed`` =
#line 21 "Cases01.fs"
    let test () =
        let id = 1L
        let _ = connection.QueryStringSingle userRow $"SELECT id, name FROM users WHERE id = {id}"
        ()

#line 3 "Cases02.fs"
module ``ST-FS-003_ factored Sqlite_statement is allowed`` =
#line 21 "Cases02.fs"
    let test () =
        let id = 1L
        let stmt = Sqlite.statement $"SELECT id, name FROM users WHERE id = {id}"
        let _ = connection.QueryStringSingle userRow stmt
        ()

#line 3 "Cases03.fs"
module ``ST-FS-003_ factored Sqlite_statement with annotation is allowed`` =
#line 21 "Cases03.fs"
    let test () =
        let id = 1L
        let stmt : SqliteStatement = Sqlite.statement $"SELECT id, name FROM users WHERE id = {id}"
        let _ = connection.QueryStringSingle userRow stmt
        ()

#line 3 "Cases04.fs"
module ``ST-FS-003_ helper function returning SqlStatement is allowed`` =
#line 21 "Cases04.fs"
    let buildQuery (id: int64) : SqliteStatement =
        Sqlite.statement $"SELECT id, name FROM users WHERE id = {id}"
    let test () =
        let _ = connection.QueryStringSingle userRow (buildQuery 1L)
        ()

#line 3 "Cases05.fs"
module ``ST-FS-003_ helper function returning FormattableString is rejected`` =
#line 21 "Cases05.fs"
    let buildRaw (id: int64) : FormattableString =
        $"SELECT id, name FROM users WHERE id = {id}"
    let test () =
        let _ = connection.QueryStringSingle userRow (buildRaw 1L)
        ()

#line 3 "Cases06.fs"
module ``ST-FS-003_ parameter typed SqlStatement is allowed`` =
#line 21 "Cases06.fs"
    let runIt (stmt: SqliteStatement) =
        let _ = connection.QueryStringSingle userRow stmt
        ()

#line 3 "Cases07.fs"
module ``ST-FS-003_ parameter typed FormattableString is rejected`` =
#line 21 "Cases07.fs"
    let runIt (stmt: FormattableString) =
        let _ = connection.QueryStringSingle userRow stmt
        ()

#line 3 "Cases08.fs"
module ``ST-FS-003_ Sqlite_statement wrapping an untraceable FormattableString is rejected`` =
#line 21 "Cases08.fs"
    let opaqueRaw () : FormattableString = $"SELECT id FROM users"
    let test () =
        let raw = opaqueRaw ()
        let stmt = Sqlite.statement raw
        let _ = connection.QueryStringSingle userRow stmt
        ()

#line 3 "Cases09.fs"
module ``ST-FS-003_ Sqlite_statement wrapping a traceable inline ___ is allowed`` =
#line 21 "Cases09.fs"
    let test () =
        let raw : FormattableString = $"SELECT id FROM users"
        let stmt = Sqlite.statement raw
        let _ = connection.QueryStringSingle userRow stmt
        ()

#line 3 "Cases10.fs"
module ``supported scalar parameters produce no diagnostic`` =
#line 21 "Cases10.fs"
    let test () =
        let id = 1L
        let name = "alice"
        connection.ExecuteString $"INSERT INTO users VALUES ({id}, {name})" |> ignore

#line 3 "Cases11.fs"
module ``unsupported hole type produces ST-FS-001`` =
#line 21 "Cases11.fs"
    let test () =
        let address = System.Net.IPAddress.Loopback
        connection.ExecuteString $"INSERT INTO requests VALUES ({address})" |> ignore

#line 3 "Cases12.fs"
module ``inline nested ___ is allowed and analyzed recursively`` =
#line 21 "Cases12.fs"
    let test () =
        let minId = 1L
        let inner : FormattableString = $"id > {minId}"
        let _ = connection.QueryString userRow $"SELECT id, name FROM users WHERE {inner}"
        ()

#line 3 "Cases13.fs"
module ``SqlFragment value spliced via op_Implicit is allowed`` =
#line 21 "Cases13.fs"
    let test () =
        let minId = 1L
        let filter = Sqlite.fragment $"id > {minId}"
        let _ = connection.QueryString userRow $"SELECT id, name FROM users WHERE {filter}"
        ()

#line 3 "Cases14.fs"
module ``Sqlite_unsafe returns obj which is allowed in a hole`` =
#line 21 "Cases14.fs"
    let test () =
        let table = Sqlite.unsafe "users"
        let id = 1L
        let _ = connection.QueryStringSingle userRow $"SELECT id, name FROM {table} WHERE id = {id}"
        ()

#line 3 "Cases15.fs"
module ``Sqlite_inList returns obj which is allowed in a hole`` =
#line 21 "Cases15.fs"
    let test () =
        let ids = [ 1L; 2L; 3L ]
        let _ = connection.QueryString userRow $"SELECT id, name FROM users WHERE id IN {Sqlite.inList ids}"
        ()

#line 3 "Cases16.fs"
module ``option-wrapped supported type is allowed`` =
#line 21 "Cases16.fs"
    let test () =
        let email : string option = Some "alice@example.com"
        connection.ExecuteString $"INSERT INTO users VALUES (1, 'alice', {email})" |> ignore

#line 3 "Cases17.fs"
module ``option of unsupported type is flagged`` =
#line 21 "Cases17.fs"
    let test () =
        let addr : System.Net.IPAddress option = Some System.Net.IPAddress.Loopback
        connection.ExecuteString $"INSERT INTO requests VALUES ({addr})" |> ignore
