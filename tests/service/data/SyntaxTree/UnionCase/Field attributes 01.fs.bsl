ImplFile
  (ParsedImplFileInput
     ("/root/UnionCase/Field attributes 01.fs", false,
      QualifiedNameOfFile Module, [],
      [SynModuleOrNamespace
         ([Module], false, NamedModule,
          [Types
             ([SynTypeDefn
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
                                         Range = (4,28--4,29) };
                                       { TypeName =
                                          SynLongIdent ([Z], [], [None])
                                         ArgExpr =
                                          Paren
                                            (Const (Int32 1, (4,33--4,34)),
                                             (4,32--4,33), Some (4,34--4,35),
                                             (4,32--4,35))
                                         Target = None
                                         AppliesToGetterAndSetter = false
                                         Range = (4,31--4,35) }]
                                     Range = (4,26--4,37) }], false, None,
                                  LongIdent
                                    (SynLongIdent ([string], [], [None])), false,
                                  PreXmlDoc ((4,26), FSharp.Compiler.Xml.XmlDocCollector),
                                  None, (4,26--4,44), { LeadingKeyword = None
                                                        MutableKeyword = None })],
                            PreXmlDoc ((4,4), FSharp.Compiler.Xml.XmlDocCollector),
                            None, (4,6--4,44), { BarRange = Some (4,4--4,5)
                                                 OfKeyword = Some (4,8--4,10) });
                         SynUnionCase
                           ([], SynIdent (B, None),
                            Fields
                              [SynField
                                 ([{ Attributes =
                                      [{ TypeName =
                                          SynLongIdent ([X], [], [None])
                                         ArgExpr = Const (Unit, (7,10--7,11))
                                         Target = None
                                         AppliesToGetterAndSetter = false
                                         Range = (7,10--7,11) }]
                                     Range = (7,8--7,13) };
                                   { Attributes =
                                      [{ TypeName =
                                          SynLongIdent ([Y], [], [None])
                                         ArgExpr = Const (Unit, (8,20--8,21))
                                         Target = Some property
                                         AppliesToGetterAndSetter = false
                                         Range = (8,10--8,21) }]
                                     Range = (8,8--8,23) }], false, Some b,
                                  LongIdent (SynLongIdent ([int], [], [None])),
                                  false,
                                  PreXmlDoc ((7,8), FSharp.Compiler.Xml.XmlDocCollector),
                                  None, (6,8--9,14), { LeadingKeyword = None
                                                       MutableKeyword = None });
                               SynField
                                 ([], false, Some c,
                                  LongIdent (SynLongIdent ([int], [], [None])),
                                  false,
                                  PreXmlDoc ((10,8), FSharp.Compiler.Xml.XmlDocCollector),
                                  None, (10,8--10,14), { LeadingKeyword = None
                                                         MutableKeyword = None })],
                            PreXmlDoc ((5,4), FSharp.Compiler.Xml.XmlDocCollector),
                            None, (5,6--10,14), { BarRange = Some (5,4--5,5)
                                                  OfKeyword = Some (5,8--5,10) })],
                        (4,4--10,14)), (4,4--10,14)), [], None, (3,5--10,14),
                  { LeadingKeyword = Type (3,0--3,4)
                    EqualsRange = Some (3,7--3,8)
                    WithKeyword = None })], (3,0--10,14))],
          PreXmlDoc ((1,0), FSharp.Compiler.Xml.XmlDocCollector), [], None,
          (1,0--10,14), { LeadingKeyword = Module (1,0--1,6) })], (true, true),
      { ConditionalDirectives = []
        WarnDirectives = []
        CodeComments = [] }, set []))
