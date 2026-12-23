// Copyright (c) Microsoft Corporation.  All Rights Reserved.  See License.txt in the project root for license information.

module internal FSharp.Compiler.XmlDocFileWriter

open FSharp.Compiler.TypedTree
open FSharp.Compiler.TcGlobals

module XmlDocWriter =

    /// Writes the XML document signature to the XmlDocSig property of each
    /// element (field, union case, etc) of the specified compilation unit.
    /// The XmlDocSig is the unique identifier of this XmlDoc in the generated Xml documentation file.
    /// The full format is described at https://learn.microsoft.com/dotnet/csharp/language-reference/language-specification/documentation-comments#id-string-format
    val ComputeXmlDocSigs: tcGlobals: TcGlobals * generatedCcu: CcuThunk -> unit

    /// Resets the XmlDocSig of each element of the specified compilation unit to the empty string.
    val ClearXmlDocSigs: generatedCcu: CcuThunk -> unit

    /// Writes the XmlDocSig property of each element (field, union case, etc)
    /// of the specified compilation unit to an XML document in a new text file.
    /// <inheritdoc> elements are written to the XML file as-is; resolution happens at tooling time.
    val WriteXmlDocFile: g: TcGlobals * assemblyName: string * generatedCcu: CcuThunk * xmlFile: string -> unit
