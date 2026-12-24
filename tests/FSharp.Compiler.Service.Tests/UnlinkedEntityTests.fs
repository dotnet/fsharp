module FSharp.Compiler.Service.Tests.UnlinkedEntityTests

open System

open Xunit

open FSharp.Compiler.AbstractIL.IL
open FSharp.Compiler.DiagnosticsLogger
open FSharp.Compiler.TypedTree

/// (#20269) A placeholder that unpickling never linked is not a readable entity — its
/// representation, attributes, augmentation and contents are all absent, so no stand-in for a
/// subset of them makes it safe. Resilience lives at the IDE read boundary instead.
[<Fact>]
let ``An unlinked entity is not linked and not readable`` () =
    let entity = Entity.NewUnlinked()

    Assert.False entity.IsLinked

    Assert.Throws<NullReferenceException>(fun () -> entity.ModuleOrNamespaceType |> ignore)
    |> ignore

let private newCcu name =
    CcuThunk.Create(
        name,
        { CcuData.FileName = None
          ILScopeRef = ILScopeRef.Local
          Stamp = 0L
          QualifiedName = None
          SourceCodeDirectory = ""
          IsFSharp = true
          IsProviderGenerated = false
          InvalidateEvent = Unchecked.defaultof<_>
          ImportProvidedType = Unchecked.defaultof<_>
          UsesFSharp20PlusQuotations = false
          Contents = Unchecked.defaultof<_>
          TryGetILModuleDef = Unchecked.defaultof<_>
          MemberSignatureEquality = Unchecked.defaultof<_>
          TypeForwarders = Unchecked.defaultof<_>
          CSharpStyleExtensionMembersCache = null
          XmlDocumentationInfo = None }
    )

/// (#20966) Fixing a thunk again to the ccu it already has is harmless; a different ccu is still an internal error.
[<Fact>]
let ``A ccu thunk can be fixed up again to the same target but not to another`` () =
    let logger = CapturingDiagnosticsLogger "Fixup"
    use _ = UseDiagnosticsLogger logger
    let thunk = CcuThunk.CreateDelayed "A"
    let target = newCcu "A"

    thunk.Fixup target
    thunk.Fixup target
    Assert.Empty logger.Diagnostics

    // Debug builds assert on the internal error that Release builds report
#if DEBUG
    let e = Assert.ThrowsAny<exn>(fun () -> thunk.Fixup(newCcu "A"))
    Assert.Contains("not delayed", e.Message)
#else
    thunk.Fixup(newCcu "A")
    Assert.Contains("not delayed", (Assert.Single logger.Diagnostics).Exception.Message)
#endif
