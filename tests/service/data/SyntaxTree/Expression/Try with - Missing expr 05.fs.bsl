ImplFile
  (ParsedImplFileInput
     ("/root/Expression/Try with - Missing expr 05.fs", false,
      QualifiedNameOfFile Module, [],
      [SynModuleOrNamespace
         ([Module], false, NamedModule,
          [Expr
             (TryWith
                (ArbitraryAfterError ("try1", (3,3--3,3)), [], (3,0--3,3),
                 Yes (3,0--3,3), Yes (3,3--3,3), { TryKeyword = (3,0--3,3)
                                                   TryToWithRange = (3,0--3,3)
                                                   WithKeyword = (3,3--3,3)
                                                   WithToEndRange = (3,3--3,3) }),
              (3,0--3,3));
           NestedModule
             (SynComponentInfo
                ([], None, [],
                 Some (LongIdent (SynLongIdent ([Nested], [], []))),
                 PreXmlDoc ((5,0), FSharp.Compiler.Xml.XmlDocCollector), false,
                 None, (5,0--5,13)), false,
              [Expr (Const (Unit, (6,4--6,6)), (6,4--6,6))], false, (5,0--6,6),
              { ModuleKeyword = Some (5,0--5,6)
                EqualsRange = Some (5,14--5,15) })],
          PreXmlDoc ((1,0), FSharp.Compiler.Xml.XmlDocCollector), [], None,
          (1,0--6,6), { LeadingKeyword = Module (1,0--1,6) })], (true, true),
      { ConditionalDirectives = []
        WarnDirectives = []
        CodeComments = [] }, set []))

(5,0)-(5,6) parse error Unexpected syntax or possible incorrect indentation: this token is offside of context started at position (3:1). Try indenting this further.
(5,0)-(5,6) parse error Expecting expression
