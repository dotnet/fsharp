ImplFile
  (ParsedImplFileInput
     ("/root/Type/Type 12.fs", false, QualifiedNameOfFile Module, [],
      [SynModuleOrNamespace
         ([Module], false, NamedModule,
          [Types
             ([SynTypeDefn
                 (SynComponentInfo
                    ([], None, [],
                     Some (LongIdent (SynLongIdent ([X], [], [None]))),
                     PreXmlDoc ((3,0), FSharp.Compiler.Xml.XmlDocCollector),
                     false, None, (3,5--3,6)),
                  Simple
                    (Union
                       (None,
                        [SynUnionCase
                           ([], SynIdent (A, None), Fields [],
                            PreXmlDoc ((3,7), FSharp.Compiler.Xml.XmlDocCollector),
                            None, (3,9--3,10), { BarRange = Some (3,7--3,8)
                                                 OfKeyword = None });
                         SynUnionCase
                           ([], SynIdent (B, None), Fields [],
                            PreXmlDoc ((3,11), FSharp.Compiler.Xml.XmlDocCollector),
                            None, (3,13--3,14), { BarRange = Some (3,11--3,12)
                                                  OfKeyword = None })],
                        (3,7--3,14)), (3,7--3,14)), [], None, (3,5--3,14),
                  { LeadingKeyword = Type (3,0--3,4)
                    EqualsRange = None
                    WithKeyword = None })], (3,0--3,14));
           Expr (Const (Unit, (5,0--5,2)), (5,0--5,2))],
          PreXmlDoc ((1,0), FSharp.Compiler.Xml.XmlDocCollector), [], None,
          (1,0--5,2), { LeadingKeyword = Module (1,0--1,6) })], (true, true),
      { ConditionalDirectives = []
        WarnDirectives = []
        CodeComments = [] }, set []))

(3,7)-(3,8) parse error Unexpected symbol '|' in type definition. Expected '=' or other token.
