// Copyright (c) Microsoft Corporation. All Rights Reserved. See License.txt in the project root for license information.
namespace FSharp.Analyzers

type ProjectEntryPoint =
    {
        Symbol: IFSharpMemberOrFunctionOrValue option
        Span: SourceSpan
        IsImplicit: bool
    }
