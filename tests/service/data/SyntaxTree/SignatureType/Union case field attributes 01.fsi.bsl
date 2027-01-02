SigFile
  (ParsedSigFileInput
     ("/root/SignatureType/Union case field attributes 01.fsi",
      QualifiedNameOfFile Module, [],
      [SynModuleOrNamespaceSig
         ([Module], false, NamedModule,
          [Types
             ([SynTypeDefnSig
                 (SynComponentInfo
                    ([], None, [],
                     Some (LongIdent (SynLongIdent ([U], [], [None]))),
                     PreXmlDoc ((3,0), FSharp.Compiler.Xml.XmlDocCollector),
                     false, None, (3,5--3,6)),
                  Simple
                    (Union
                       (None,
                        [SynUnionCase
                           ([], SynIdent (A, None),
                            Fields
                              [SynField
                                 ([{ Attributes =
                                      [{ TypeName =
                                          SynLongIdent ([X], [], [None])
                                         ArgExpr = Const (Unit, (4,13--4,14))
                                         Target = None
                                         AppliesToGetterAndSetter = false
                                         Range = (4,13--4,14) }]
                                     Range = (4,11--4,16) }], false, Some a,
                                  LongIdent (SynLongIdent ([int], [], [None])),
                                  false,
                                  PreXmlDoc ((4,11), FSharp.Compiler.Xml.XmlDocCollector),
                                  None, (4,11--4,23), { LeadingKeyword = None
                                                        MutableKeyword = None });
                               SynField
                                 ([{ Attributes =
                                      [{ TypeName =
                                          SynLongIdent ([Y], [], [None])
                                         ArgExpr = Const (Unit, (4,28--4,29))
                                         Target = None
                                         AppliesToGetterAndSetter = false
                                         Range = (4,28--4,29) }]
                                     Range = (4,26--4,31) }], false, None,
                                  LongIdent
                                    (SynLongIdent ([string], [], [None])), false,
                                  PreXmlDoc ((4,26), FSharp.Compiler.Xml.XmlDocCollector),
                                  None, (4,26--4,38), { LeadingKeyword = None
                                                        MutableKeyword = None })],
                            PreXmlDoc ((4,4), FSharp.Compiler.Xml.XmlDocCollector),
                            None, (4,6--4,38), { BarRange = Some (4,4--4,5)
                                                 OfKeyword = Some (4,8--4,10) })],
                        (4,4--4,38)), (4,4--4,38)), [], (3,5--4,38),
                  { LeadingKeyword = Type (3,0--3,4)
                    EqualsRange = Some (3,7--3,8)
                    WithKeyword = None })], (3,0--4,38));
           Exception
             (SynExceptionSig
                (SynExceptionDefnRepr
                   ([],
                    SynUnionCase
                      ([], SynIdent (E, None),
                       Fields
                         [SynField
                            ([{ Attributes =
                                 [{ TypeName = SynLongIdent ([X], [], [None])
                                    ArgExpr = Const (Unit, (6,17--6,18))
                                    Target = None
                                    AppliesToGetterAndSetter = false
                                    Range = (6,17--6,18) }]
                                Range = (6,15--6,20) }], false, Some a,
                             LongIdent (SynLongIdent ([int], [], [None])), false,
                             PreXmlDoc ((6,15), FSharp.Compiler.Xml.XmlDocCollector),
                             None, (6,15--6,27), { LeadingKeyword = None
                                                   MutableKeyword = None })],
                       PreXmlDocEmpty, None, (6,10--6,27),
                       { BarRange = None
                         OfKeyword = Some (6,12--6,14) }), None,
                    PreXmlDoc ((6,0), FSharp.Compiler.Xml.XmlDocCollector), None,
                    (6,0--6,27), { ExceptionKeyword = (6,0--6,9) }), None, [],
                 (6,0--6,27)), (6,0--6,27))],
          PreXmlDoc ((1,0), FSharp.Compiler.Xml.XmlDocCollector), [], None,
          (1,0--6,27), { LeadingKeyword = Module (1,0--1,6) })],
      { ConditionalDirectives = []
        WarnDirectives = []
        CodeComments = [] }, set []))
