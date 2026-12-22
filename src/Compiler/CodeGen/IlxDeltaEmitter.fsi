/// Emits Edit-and-Continue deltas that update the bodies of methods the running module already
/// holds. The caller compiles the edited source to a fresh image. The emitter pairs the fresh
/// definitions with the running module's by structural key and rewrites the updated bodies into
/// the running module's token space.
module internal FSharp.Compiler.IlxDeltaEmitter

open System
open FSharp.Compiler.AbstractIL.BinaryConstants
open FSharp.Compiler.AbstractIL.DeltaMetadataTypes
open FSharp.Compiler.AbstractIL.ILDeltaHandles
open FSharp.Compiler.EditAndContinue

/// Why an edit needs a rebuild. The baseline does not change.
[<RequireQualifiedAccess>]
type BodyEditRefusal =
    /// An updated method has no unique definition in the running module or in the fresh image.
    | MethodNotFound of method: string
    /// A definition that the updated bodies use changed its metadata.
    | MetadataChanged of definition: string * detail: string
    /// The updated bodies use a definition that the running module does not hold.
    | UnsupportedAddition of definition: string * reason: string
    /// The updated bodies use a construct that the emitter cannot express in a delta.
    | UnsupportedConstruct of detail: string
    /// The fresh portable PDB is missing or was not written with the fresh image.
    | DebugInformationMismatch of detail: string
    /// The edit changes compiler-generated classes whose instances may hold another lambda's place: a
    /// method that creates them changed in this edit or an earlier delta without proof that they kept it.
    | AmbiguousClosureIdentity of classes: string list

    member Message: string

type MethodBodyDeltaRequest =
    {
        Baseline: HotReloadBaseline.FSharpEmitBaseline
        /// The methods whose bodies the edit changed, keyed as HotReloadMetadataIdentity reads them.
        UpdatedMethods: MethodDefinitionKey list
        /// The PE image of the edited compile.
        Image: byte[]
        /// The portable PDB written with Image. Required when the baseline has a portable PDB.
        Pdb: byte[] option
        /// Compiler-generated classes that the caller proved keep their place, from the fresh TypeDef token in
        /// Image to the TypeDef token of the running class: where the committed body of each method that
        /// creates the class makes an instance, the fresh body makes one of the same class for the same
        /// lambda. The emitter counts a proof only when it pairs the two definitions the same way. A class
        /// whose creating method changes without a proof cannot change its code in this or a later delta.
        /// Empty without such proof.
        ProvenClosureClasses: Map<int, int>
    }

type IlxDelta =
    {
        Metadata: byte[]
        IL: byte[]
        Pdb: byte[] option
        EncLog: (TableName * int * EditAndContinueOperation) array
        EncMap: (TableName * int) array
        /// The re-emitted methods in the running module's token space, in row order. Besides the
        /// requested methods, these include the methods of the closure classes the bodies use.
        UpdatedMethodTokens: int list
        /// The types that declare the re-emitted methods, in row order.
        UpdatedTypeTokens: int list
        /// The (fresh token, delta token, literal) of each string the re-emitted bodies load.
        UserStringUpdates: (int * int * string) list
        RequiredCapabilities: EditAndContinueCapability list
        GenerationId: Guid
        BaseGenerationId: Guid
        /// The baseline for the next delta, once the runtime applied this one.
        NextBaseline: HotReloadBaseline.FSharpEmitBaseline
    }

/// Returns ValueNone when the request updates no method, so an empty edit has no generation.
val emitMethodBodyDelta: request: MethodBodyDeltaRequest -> Result<IlxDelta voption, BodyEditRefusal>
