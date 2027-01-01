// Copyright (c) Microsoft Corporation. All Rights Reserved. See License.txt in the project root for license information.
namespace FSharp.Analyzers

/// An explicit entry-point member, or the last implementation file whose startup code
/// forms the implicit entry point. Implicit main is synthesized after the checked tree.
type ProjectEntryPoint =
    { Symbol: IFSharpMemberOrFunctionOrValue option
      Span: SourceSpan
      IsImplicit: bool }
