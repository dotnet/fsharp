ImplFile
  (ParsedImplFileInput
     ("/root/Nullness/NullBeforeType.fs", false, QualifiedNameOfFile Module, [],
      [SynModuleOrNamespace
         ([Module], false, NamedModule,
          [Let
             (false,
              [SynBinding
                 (None, Normal, false, false, [],
                  PreXmlDoc ((3,0), FSharp.Compiler.Xml.XmlDocCollector),
                  SynValData
                    (None, SynValInfo ([], SynArgInfo ([], false, None)), None),
                  Named (SynIdent (x, None), false, None, (3,4--3,5)),
                  Some
                    (SynBindingReturnInfo
                       (WithNull
                          (LongIdent (SynLongIdent ([string], [], [None])),
                           false, (3,7--3,20), { BarRange = (3,12--3,13) }),
                        (3,7--3,20), [], { ColonRange = Some (3,5--3,6) })),
                  Typed
                    (Const (String ("hi", Regular, (3,23--3,27)), (3,23--3,27)),
                     WithNull
                       (LongIdent (SynLongIdent ([string], [], [None])), false,
                        (3,7--3,20), { BarRange = (3,12--3,13) }), (3,23--3,27)),
                  (3,4--3,5), Yes (3,0--3,27),
                  { LeadingKeyword = Let (3,0--3,3)
                    InlineKeyword = None
                    EqualsRange = Some (3,21--3,22) })], (3,0--3,27),
              { InKeyword = None });
           Let
             (false,
              [SynBinding
                 (None, Normal, false, false, [],
                  PreXmlDoc ((5,0), FSharp.Compiler.Xml.XmlDocCollector),
                  SynValData
                    (None,
                     SynValInfo
                       ([[SynArgInfo ([], false, Some x)]],
                        SynArgInfo ([], false, None)), None),
                  LongIdent
                    (SynLongIdent ([f], [], [None]), None, None,
                     Pats
                       [Paren
                          (Typed
                             (Named
                                (SynIdent (x, None), false, None, (5,7--5,8)),
                              WithNull
                                (LongIdent (SynLongIdent ([string], [], [None])),
                                 false, (5,10--5,23),
                                 { BarRange = (5,15--5,16) }), (5,7--5,23)),
                           (5,6--5,24))], None, (5,4--5,24)), None,
                  LongIdent
                    (false,
                     SynLongIdent ([x; Length], [(5,28--5,29)], [None; None]),
                     None, (5,27--5,35)), (5,4--5,24), NoneAtLet,
                  { LeadingKeyword = Let (5,0--5,3)
                    InlineKeyword = None
                    EqualsRange = Some (5,25--5,26) })], (5,0--5,35),
              { InKeyword = None })],
          PreXmlDoc ((1,0), FSharp.Compiler.Xml.XmlDocCollector), [], None,
          (1,0--5,35), { LeadingKeyword = Module (1,0--1,6) })], (true, true),
      { ConditionalDirectives = []
        WarnDirectives = []
        CodeComments = [] }, set []))

(3,7)-(3,11) parse error 'null' must come after the type in a nullable reference type, as in 'string | null'.
(5,10)-(5,14) parse error 'null' must come after the type in a nullable reference type, as in 'string | null'.
