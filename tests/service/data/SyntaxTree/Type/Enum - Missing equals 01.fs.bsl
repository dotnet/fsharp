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
                            Const (Int32 1, (3,13--3,14)),
                            PreXmlDoc ((3,7), FSharp.Compiler.Xml.XmlDocCollector),
                            (3,9--3,14), { BarRange = Some (3,7--3,8)
                                           EqualsRange = (3,11--3,12) });
                         SynEnumCase
                           ([], SynIdent (B, None),
                            Const (Int32 2, (3,21--3,22)),
                            PreXmlDoc ((3,15), FSharp.Compiler.Xml.XmlDocCollector),
                            (3,17--3,22), { BarRange = Some (3,15--3,16)
                                            EqualsRange = (3,19--3,20) })],
                        (3,7--3,22)), (3,7--3,22)), [], None, (3,5--3,22),
                  { LeadingKeyword = Type (3,0--3,4)
                    EqualsRange = None
                    WithKeyword = None })], (3,0--3,22));
           Let
             (false,
              [SynBinding
                 (None, Normal, false, false, [],
                  PreXmlDoc ((5,0), FSharp.Compiler.Xml.XmlDocCollector),
                  SynValData
                    (None, SynValInfo ([], SynArgInfo ([], false, None)), None),
                  Named (SynIdent (x, None), false, None, (5,4--5,5)), None,
                  Const (Int32 1, (5,8--5,9)), (5,4--5,5), Yes (5,0--5,9),
                  { LeadingKeyword = Let (5,0--5,3)
                    InlineKeyword = None
                    EqualsRange = Some (5,6--5,7) })], (5,0--5,9),
              { InKeyword = None })],
          PreXmlDoc ((1,0), FSharp.Compiler.Xml.XmlDocCollector), [], None,
          (1,0--5,9), { LeadingKeyword = Module (1,0--1,6) })], (true, true),
      { ConditionalDirectives = []
        WarnDirectives = []
        CodeComments = [] }, set []))

(3,7)-(3,8) parse error Missing '=' in type definition.
