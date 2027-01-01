module FRANK003Cases
open Frank.Builder
open Frank.JsonHome

module ``HrefVarExtra`` =


    let handler (ctx: Microsoft.AspNetCore.Http.HttpContext) =
        task { return () }

    // This should trigger FRANK003 - "prodId" matches no {..} in the template
    let hrefVarExtraResource =
        resource "/products/{id}" {
            rel "tag:example.com,2026:product"
            hrefVar "prodId" "https://example.com/param/product-id" // Typo - should be "id"
            get handler
        }

module ``HrefVarMissing`` =




    let handler (ctx: Microsoft.AspNetCore.Http.HttpContext) =
        task { return () }

    // This should trigger FRANK003 - "id" has no hrefVar declaration
    let hrefVarMissingResource =
        resource "/products/{id}" {
            rel "tag:example.com,2026:product"
            get handler
        }

module ``HrefVarValid`` =




    let handler (ctx: Microsoft.AspNetCore.Http.HttpContext) =
        task { return () }

    // This should NOT trigger FRANK003 - "id" matches the template exactly
    let hrefVarValidResource =
        resource "/products/{id}" {
            rel "tag:example.com,2026:product"
            hrefVar "id" "https://example.com/param/product-id"
            get handler
        }

module ``HrefVarWithLet`` =




    let handler (ctx: Microsoft.AspNetCore.Http.HttpContext) =
        task { return () }

    let private idVarUri = "https://example.com/param/product-id"

    // This should NOT trigger FRANK003 - hrefVar is declared correctly, using a
    // non-literal (module-level `let`-bound) uri argument.
    //
    // NOTE: an intervening `let` *inside* the `resource { }` CE body was not
    // used here because ResourceBuilder only defines `Yield`/`Run` plus
    // `[<CustomOperation>]` members (no `Combine`/`Delay`/`For`), so F# rejects
    // mixing a plain `let` between custom operations with error FS0708
    // ("may only be used if the computation expression builder defines a 'For'
    // method"). The analyzer's `SynExpr.LetOrUse` handling in `collectHrefVars`
    // is exercised instead via the module-level `let` feeding a non-literal
    // argument into `hrefVar`.
    let hrefVarWithLetResource =
        resource "/products/{id}" {
            rel "tag:example.com,2026:product"
            hrefVar "id" idVarUri
            get handler
        }
