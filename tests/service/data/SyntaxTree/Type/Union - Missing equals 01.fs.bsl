ImplFile
  (ParsedImplFileInput
     ("/root/Type/Union - Missing equals 01.fs", false,
      QualifiedNameOfFile Module, [],
      [SynModuleOrNamespace
         ([Module], false, NamedModule,
          [Types
             ([SynTypeDefn
                 (SynComponentInfo
                    ([], None, [],
                     Some
                       (LongIdent
                          (SynLongIdent
                             ([TrackIndexOrHardwareTrackIndex], [], [None]))),
                     PreXmlDoc ((3,0), FSharp.Compiler.Xml.XmlDocCollector),
                     false, None, (3,5--3,35)),
                  Simple
                    (Union
                       (None,
                        [SynUnionCase
                           ([], SynIdent (HardwareTrack, None),
                            Fields
                              [SynField
                                 ([], false, None,
                                  LongIdent (SynLongIdent ([int], [], [None])),
                                  false,
                                  PreXmlDoc ((4,19), FSharp.Compiler.Xml.XmlDocCollector),
                                  None, (4,19--4,22), { LeadingKeyword = None
                                                        MutableKeyword = None })],
                            PreXmlDoc ((4,0), FSharp.Compiler.Xml.XmlDocCollector),
                            None, (4,2--4,22), { BarRange = Some (4,0--4,1)
                                                 OfKeyword = Some (4,16--4,18) });
                         SynUnionCase
                           ([], SynIdent (VirtualTrack, None),
                            Fields
                              [SynField
                                 ([], false, None,
                                  LongIdent
                                    (SynLongIdent ([TrackIndex], [], [None])),
                                  false,
                                  PreXmlDoc ((5,18), FSharp.Compiler.Xml.XmlDocCollector),
                                  None, (5,18--5,28), { LeadingKeyword = None
                                                        MutableKeyword = None })],
                            PreXmlDoc ((5,0), FSharp.Compiler.Xml.XmlDocCollector),
                            None, (5,2--5,28), { BarRange = Some (5,0--5,1)
                                                 OfKeyword = Some (5,15--5,17) })],
                        (4,0--5,28)), (4,0--5,28)), [], None, (3,5--5,28),
                  { LeadingKeyword = Type (3,0--3,4)
                    EqualsRange = None
                    WithKeyword = None })], (3,0--5,28));
           Let
             (false,
              [SynBinding
                 (None, Normal, false, false, [],
                  PreXmlDoc ((7,0), FSharp.Compiler.Xml.XmlDocCollector),
                  SynValData
                    (None, SynValInfo ([], SynArgInfo ([], false, None)), None),
                  Named (SynIdent (x, None), false, None, (7,4--7,5)), None,
                  Const (Int32 1, (7,8--7,9)), (7,4--7,5), Yes (7,0--7,9),
                  { LeadingKeyword = Let (7,0--7,3)
                    InlineKeyword = None
                    EqualsRange = Some (7,6--7,7) })], (7,0--7,9),
              { InKeyword = None })],
          PreXmlDoc ((1,0), FSharp.Compiler.Xml.XmlDocCollector), [], None,
          (1,0--7,9), { LeadingKeyword = Module (1,0--1,6) })], (true, true),
      { ConditionalDirectives = []
        WarnDirectives = []
        CodeComments = [] }, set []))

(4,0)-(4,1) parse error Missing '=' in type definition.
