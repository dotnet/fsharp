SigFile
  (ParsedSigFileInput
     ("/root/SignatureType/Union - Missing equals 01.fsi",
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
                           ([], SynIdent (A, None), Fields [],
                            PreXmlDoc ((3,7), FSharp.Compiler.Xml.XmlDocCollector),
                            None, (3,9--3,10), { BarRange = Some (3,7--3,8)
                                                 OfKeyword = None });
                         SynUnionCase
                           ([], SynIdent (B, None), Fields [],
                            PreXmlDoc ((3,11), FSharp.Compiler.Xml.XmlDocCollector),
                            None, (3,13--3,14), { BarRange = Some (3,11--3,12)
                                                  OfKeyword = None })],
                        (3,7--3,14)), (3,7--3,14)), [], (3,5--3,14),
                  { LeadingKeyword = Type (3,0--3,4)
                    EqualsRange = None
                    WithKeyword = None })], (3,0--3,14));
           Types
             ([SynTypeDefnSig
                 (SynComponentInfo
                    ([], None, [],
                     Some (LongIdent (SynLongIdent ([E], [], [None]))),
                     PreXmlDoc ((5,0), FSharp.Compiler.Xml.XmlDocCollector),
                     false, None, (5,5--5,6)),
                  Simple
                    (Enum
                       ([SynEnumCase
                           ([], SynIdent (C, None), Const (Int32 1, (6,6--6,7)),
                            PreXmlDoc ((6,0), FSharp.Compiler.Xml.XmlDocCollector),
                            (6,2--6,7), { BarRange = Some (6,0--6,1)
                                          EqualsRange = (6,4--6,5) });
                         SynEnumCase
                           ([], SynIdent (D, None), Const (Int32 2, (7,6--7,7)),
                            PreXmlDoc ((7,0), FSharp.Compiler.Xml.XmlDocCollector),
                            (7,2--7,7), { BarRange = Some (7,0--7,1)
                                          EqualsRange = (7,4--7,5) })],
                        (6,0--7,7)), (6,0--7,7)), [], (5,5--7,7),
                  { LeadingKeyword = Type (5,0--5,4)
                    EqualsRange = None
                    WithKeyword = None })], (5,0--7,7));
           Val
             (SynValSig
                ([], SynIdent (x, None), SynValTyparDecls (None, true),
                 LongIdent (SynLongIdent ([int], [], [None])),
                 SynValInfo ([], SynArgInfo ([], false, None)), false, false,
                 PreXmlDoc ((9,0), FSharp.Compiler.Xml.XmlDocCollector),
                 Single None, None, (9,0--9,10),
                 { LeadingKeyword = Val (9,0--9,3)
                   InlineKeyword = None
                   WithKeyword = None
                   EqualsRange = None }), (9,0--9,10))],
          PreXmlDoc ((1,0), FSharp.Compiler.Xml.XmlDocCollector), [], None,
          (1,0--9,10), { LeadingKeyword = Module (1,0--1,6) })],
      { ConditionalDirectives = []
        WarnDirectives = []
        CodeComments = [] }, set []))

(3,7)-(3,8) parse error Missing '=' in type definition.
(6,0)-(6,1) parse error Missing '=' in type definition.
