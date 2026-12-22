/// Maps edited method bodies to the tokens of the running module.
module internal FSharp.Compiler.IlxDeltaEmitter

open System

open FSharp.Compiler.AbstractIL.BinaryConstants
open FSharp.Compiler.AbstractIL.DeltaMetadataTypes
open FSharp.Compiler.AbstractIL.ILDeltaHandles
open FSharp.Compiler.EditAndContinue

/// A refused edit leaves the baseline unchanged.
[<RequireQualifiedAccess>]
type BodyEditRefusal =
    /// An updated method has no unique definition in the running module or in the fresh image.
    | MethodNotFound of method: string
    | MetadataChanged of definition: string * detail: string
    | UnsupportedAddition of definition: string * reason: string
    | UnsupportedConstruct of detail: string
    /// The fresh portable PDB is missing or was not written with the fresh image.
    | DebugInformationMismatch of detail: string
    | AmbiguousClosureIdentity of classes: string list

    member Message: string

type MethodBodyDeltaRequest =
    {
        Baseline: HotReloadBaseline.FSharpEmitBaseline
        UpdatedMethods: MethodDefinitionKey list
        Image: byte[]
        /// Required when the baseline includes a portable PDB.
        Pdb: byte[] option
        /// Maps fresh TypeDef tokens to live TypeDef tokens only for closures that retain their lambda identity.
        /// If a creator changes without this proof, later deltas cannot update that closure.
        ProvenClosureClasses: Map<int, int>
    }

type IlxDelta =
    {
        Metadata: byte[]
        IL: byte[]
        Pdb: byte[] option
        EncLog: (TableName * int * EditAndContinueOperation) array
        EncMap: (TableName * int) array
        /// Includes methods of affected closures, in MethodDef row order.
        UpdatedMethodTokens: int list
        UpdatedTypeTokens: int list
        /// The (fresh token, delta token, literal) of each string the re-emitted bodies load.
        UserStringUpdates: (int * int * string) list
        RequiredCapabilities: EditAndContinueCapability list
        GenerationId: Guid
        BaseGenerationId: Guid
        /// Commit only after the runtime accepts the delta.
        NextBaseline: HotReloadBaseline.FSharpEmitBaseline
    }

/// Returns ValueNone when the request updates no method, so an empty edit has no generation.
val emitMethodBodyDelta: request: MethodBodyDeltaRequest -> Result<IlxDelta voption, BodyEditRefusal>
