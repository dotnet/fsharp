ImplFile
  (ParsedImplFileInput
     ("/root/Type/Enum - Missing equals 01.fs", false,
      QualifiedNameOfFile Module, [],
      [SynModuleOrNamespace
         ([Module], false, NamedModule,
          [Types
             ([SynTypeDefn
                 (SynComponentInfo
                    ([], None, [],
                     Some (LongIdent (SynLongIdent ([E], [], [None]))),
                     PreXmlDoc ((3,0), FSharp.Compiler.Xml.XmlDocCollector),
                     false, None, (3,5--3,6)),
                  Simple
                    (Enum
                       ([SynEnumCase
                           ([], SynIdent (A, None),
                            ArbitraryAfterError
                              ("attrUnionCaseDecl", (3,12--3,12)),
                            PreXmlDoc ((3,7), FSharp.Compiler.Xml.XmlDocCollector),
                            (3,9--3,12), { BarRange = Some (3,7--3,8)
                                           EqualsRange = (3,11--3,12) })],
                        (3,7--3,14)), (3,7--3,14)), [], None, (3,5--3,14),
                  { LeadingKeyword = Type (3,0--3,4)
                    EqualsRange = None
                    WithKeyword = None })], (3,0--3,14))],
          PreXmlDoc ((1,0), FSharp.Compiler.Xml.XmlDocCollector), [], None,
          (1,0--3,14), { LeadingKeyword = Module (1,0--1,6) })], (true, true),
      { ConditionalDirectives = []
        WarnDirectives = []
        CodeComments = [] }, set []))

(3,13)-(3,14) parse error Unexpected start of structured construct in union case
(3,7)-(3,8) parse error Missing '=' in type definition.
(5,0)-(5,3) parse error Unexpected keyword 'let' or 'use' in implementation file
