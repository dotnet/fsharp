ImplFile
  (ParsedImplFileInput
     ("/root/Exception/Field attributes 01.fs", false,
      QualifiedNameOfFile Module, [],
      [SynModuleOrNamespace
         ([Module], false, NamedModule,
          [Exception
             (SynExceptionDefn
                (SynExceptionDefnRepr
                   ([],
                    SynUnionCase
                      ([], SynIdent (E, None),
                       Fields
                         [SynField
                            ([{ Attributes =
                                 [{ TypeName = SynLongIdent ([X], [], [None])
                                    ArgExpr = Const (Unit, (3,17--3,18))
                                    Target = None
                                    AppliesToGetterAndSetter = false
                                    Range = (3,17--3,18) }]
                                Range = (3,15--3,20) }], false, Some a,
                             LongIdent (SynLongIdent ([int], [], [None])), false,
                             PreXmlDoc ((3,15), FSharp.Compiler.Xml.XmlDocCollector),
                             None, (3,15--3,27), { LeadingKeyword = None
                                                   MutableKeyword = None });
                          SynField
                            ([{ Attributes =
                                 [{ TypeName = SynLongIdent ([Y], [], [None])
                                    ArgExpr = Const (Unit, (3,32--3,33))
                                    Target = None
                                    AppliesToGetterAndSetter = false
                                    Range = (3,32--3,33) }]
                                Range = (3,30--3,35) }], false, None,
                             LongIdent (SynLongIdent ([string], [], [None])),
                             false,
                             PreXmlDoc ((3,30), FSharp.Compiler.Xml.XmlDocCollector),
                             None, (3,30--3,42), { LeadingKeyword = None
                                                   MutableKeyword = None })],
                       PreXmlDocEmpty, None, (3,10--3,42),
                       { BarRange = None
                         OfKeyword = Some (3,12--3,14) }), None,
                    PreXmlDoc ((3,0), FSharp.Compiler.Xml.XmlDocCollector), None,
                    (3,0--3,42), { ExceptionKeyword = (3,0--3,9) }), None, [],
                 (3,0--3,42)), (3,0--3,42))],
          PreXmlDoc ((1,0), FSharp.Compiler.Xml.XmlDocCollector), [], None,
          (1,0--3,42), { LeadingKeyword = Module (1,0--1,6) })], (true, true),
      { ConditionalDirectives = []
        WarnDirectives = []
        CodeComments = [] }, set []))
