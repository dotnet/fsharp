ImplFile
  (ParsedImplFileInput
     ("/root/UnionCase/Field attributes 02.fs", false,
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
                                     Range = (4,11--4,16) }], false, None,
                                  FromParseError (4,16--4,16), false,
                                  PreXmlDoc ((4,11), FSharp.Compiler.Xml.XmlDocCollector),
                                  None, (4,11--4,16), { LeadingKeyword = None
                                                        MutableKeyword = None })],
                            PreXmlDoc ((4,4), FSharp.Compiler.Xml.XmlDocCollector),
                            None, (4,6--4,16), { BarRange = Some (4,4--4,5)
                                                 OfKeyword = Some (4,8--4,10) });
                         SynUnionCase
                           ([], SynIdent (B, None),
                            Fields
                              [SynField
                                 ([], false, None,
                                  LongIdent (SynLongIdent ([int], [], [None])),
                                  false,
                                  PreXmlDoc ((5,11), FSharp.Compiler.Xml.XmlDocCollector),
                                  None, (5,11--5,14), { LeadingKeyword = None
                                                        MutableKeyword = None })],
                            PreXmlDoc ((5,4), FSharp.Compiler.Xml.XmlDocCollector),
                            None, (5,6--5,14), { BarRange = Some (5,4--5,5)
                                                 OfKeyword = Some (5,8--5,10) })],
                        (4,4--5,14)), (4,4--5,14)), [], None, (3,5--5,14),
                  { LeadingKeyword = Type (3,0--3,4)
                    EqualsRange = Some (3,7--3,8)
                    WithKeyword = None })], (3,0--5,14));
           Types
             ([SynTypeDefn
                 (SynComponentInfo
                    ([], None, [],
                     Some (LongIdent (SynLongIdent ([V], [], [None]))),
                     PreXmlDoc ((7,0), FSharp.Compiler.Xml.XmlDocCollector),
                     false, None, (7,5--7,6)),
                  Simple
                    (Union
                       (None,
                        [SynUnionCase
                           ([], SynIdent (V, None),
                            Fields
                              [SynField
                                 ([{ Attributes =
                                      [{ TypeName =
                                          SynLongIdent ([X], [], [None])
                                         ArgExpr = Const (Unit, (7,16--7,17))
                                         Target = None
                                         AppliesToGetterAndSetter = false
                                         Range = (7,16--7,17) }]
                                     Range = (7,14--7,19) }], false, Some v,
                                  LongIdent (SynLongIdent ([int], [], [None])),
                                  false,
                                  PreXmlDoc ((7,14), FSharp.Compiler.Xml.XmlDocCollector),
                                  None, (7,14--7,26), { LeadingKeyword = None
                                                        MutableKeyword = None })],
                            PreXmlDoc ((7,9), FSharp.Compiler.Xml.XmlDocCollector),
                            None, (7,9--7,26), { BarRange = None
                                                 OfKeyword = Some (7,11--7,13) })],
                        (7,9--7,26)), (7,9--7,26)), [], None, (7,5--7,26),
                  { LeadingKeyword = Type (7,0--7,4)
                    EqualsRange = Some (7,7--7,8)
                    WithKeyword = None })], (7,0--7,26))],
          PreXmlDoc ((1,0), FSharp.Compiler.Xml.XmlDocCollector), [], None,
          (1,0--7,26), { LeadingKeyword = Module (1,0--1,6) })], (true, true),
      { ConditionalDirectives = []
        WarnDirectives = []
        CodeComments = [] }, set []))

(5,4)-(5,5) parse error Unexpected symbol '|' in union case
