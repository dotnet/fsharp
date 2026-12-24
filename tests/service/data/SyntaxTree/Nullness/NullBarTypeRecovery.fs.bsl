ImplFile
  (ParsedImplFileInput
     ("/root/Nullness/NullBarTypeRecovery.fs", false, QualifiedNameOfFile Module,
      [],
      [SynModuleOrNamespace
         ([Module], false, NamedModule,
          [Let
             (false,
              [SynBinding
                 (None, Normal, false, false, [],
                  PreXmlDoc ((3,0), FSharp.Compiler.Xml.XmlDocCollector),
                  SynValData
                    (None, SynValInfo ([], SynArgInfo ([], false, None)), None),
                  Named (SynIdent (notAValue, None), false, None, (3,4--3,13)),
                  Some
                    (SynBindingReturnInfo
                       (WithNull
                          (LongIdent (SynLongIdent ([string], [], [None])),
                           false, (3,15--3,28), { BarRange = (3,20--3,21) }),
                        (3,15--3,28), [], { ColonRange = Some (3,13--3,14) })),
                  Typed
                    (Const (String ("hi", Regular, (3,31--3,35)), (3,31--3,35)),
                     WithNull
                       (LongIdent (SynLongIdent ([string], [], [None])), false,
                        (3,15--3,28), { BarRange = (3,20--3,21) }), (3,31--3,35)),
                  (3,4--3,13), Yes (3,0--3,35),
                  { LeadingKeyword = Let (3,0--3,3)
                    InlineKeyword = None
                    EqualsRange = Some (3,29--3,30) })], (3,0--3,35),
              { InKeyword = None });
           Let
             (false,
              [SynBinding
                 (None, Normal, false, false, [],
                  PreXmlDoc ((4,0), FSharp.Compiler.Xml.XmlDocCollector),
                  SynValData
                    (None,
                     SynValInfo
                       ([[SynArgInfo ([], false, Some x)]],
                        SynArgInfo ([], false, None)), None),
                  LongIdent
                    (SynLongIdent ([getLength], [], [None]), None, None,
                     Pats
                       [Paren
                          (Typed
                             (Named
                                (SynIdent (x, None), false, None, (4,15--4,16)),
                              WithNull
                                (LongIdent (SynLongIdent ([string], [], [None])),
                                 false, (4,18--4,31),
                                 { BarRange = (4,23--4,24) }), (4,15--4,31)),
                           (4,14--4,32))], None, (4,4--4,32)), None,
                  LongIdent
                    (false,
                     SynLongIdent ([x; Length], [(4,36--4,37)], [None; None]),
                     None, (4,35--4,43)), (4,4--4,32), NoneAtLet,
                  { LeadingKeyword = Let (4,0--4,3)
                    InlineKeyword = None
                    EqualsRange = Some (4,33--4,34) })], (4,0--4,43),
              { InKeyword = None })],
          PreXmlDoc ((1,0), FSharp.Compiler.Xml.XmlDocCollector), [], None,
          (1,0--4,43), { LeadingKeyword = Module (1,0--1,6) })], (true, true),
      { ConditionalDirectives = []
        WarnDirectives = []
        CodeComments = [] }, set []))

(3,15)-(3,28) parse error Nullable reference types are written '<type> | null', not 'null | <type>'.
(4,18)-(4,31) parse error Nullable reference types are written '<type> | null', not 'null | <type>'.
