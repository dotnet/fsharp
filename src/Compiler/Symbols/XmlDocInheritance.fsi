// Copyright (c) Microsoft Corporation.  All Rights Reserved.  See License.txt in the project root for license information.

module internal FSharp.Compiler.XmlDocInheritance

/// Expands `<inheritdoc>` elements in XML documentation text.
/// The caller provides a `resolveCref` function to look up documentation by cref string.
/// Takes an optional implicit target cref for resolving <inheritdoc/> without cref attribute.
/// Takes a set of visited signatures to prevent cycles.
/// Takes a pre-computed xmlText string, avoiding an extra GetXmlText() call.
val expandInheritDocFromXmlText:
    resolveCref: (string -> string voption) ->
    implicitTargetCrefOpt: string option ->
    visited: Set<string> ->
    xmlText: string ->
        string
