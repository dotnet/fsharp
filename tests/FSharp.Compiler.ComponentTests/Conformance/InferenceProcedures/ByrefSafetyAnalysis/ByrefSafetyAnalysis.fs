// Copyright (c) Microsoft Corporation.  All Rights Reserved.  See License.txt in the project root for license information.

namespace Conformance.InferenceProcedures

open Xunit
open FSharp.Test
open FSharp.Test.Compiler

module ByrefSafetyAnalysis =
    let withPrelude =
        withReferences [
            FsFromPath (__SOURCE_DIRECTORY__ ++ "Prelude.fs")
            |> withName "Prelude"
        ]

    let verifyCompile compilation =
        compilation
        |> asExe
        |> withNoWarn 3370
        |> withOptions ["--test:ErrorRanges"]
        |> withPrelude
        |> compile

    let verifyCompileAndRun compilation =
        compilation
        |> asExe
        |> withNoWarn 3370
        |> withOptions ["--test:ErrorRanges"]
        |> withPrelude
        |> compileAndRun

    // SOURCE=Migrated02.fs SCFLAGS="--test:ErrorRanges"                                  # Migrated02.fs
    [<Theory; FileInlineData("MigratedTest02.fs")>]
    let``MigratedTest02_fs`` compilation =
        compilation
        |> getCompilation
        |> verifyCompileAndRun |> shouldSucceed

    // SOURCE=E_Migrated02.fs SCFLAGS="--test:ErrorRanges"                                # E_Migrated02.fs
    [<Theory; FileInlineData("E_MigratedTest02.fs")>]
    let``E_Migrated02_fs`` compilation =
        compilation
        |> getCompilation
        |> verifyCompile
        |> shouldFail
        |> withDiagnostics [
            (Warning 193, Line 165, Col 9, Line 165, Col 22, "This expression is a function value, i.e. is missing arguments. Its type is byref<int> -> unit.")
            (Warning 193, Line 183, Col 9, Line 183, Col 20, "This expression is a function value, i.e. is missing arguments. Its type is int -> byref<int> -> unit.")
            (Warning 193, Line 198, Col 9, Line 198, Col 24, "This expression is a function value, i.e. is missing arguments. Its type is inref<int> * int -> unit.")
            (Warning 20, Line 206, Col 9, Line 206, Col 18, "The result of this expression has type 'byref<int> * int' and is implicitly ignored. Consider using 'ignore' to discard this value explicitly, e.g. 'expr |> ignore', or 'let' to bind the result to a name, e.g. 'let result = expr'.")
            (Error 3209, Line 13, Col 18, Line 13, Col 19, "The address of the variable 'y' or a related expression cannot be used at this point. This is to ensure the address of the local value does not escape its scope.")
            (Error 3209, Line 20, Col 18, Line 20, Col 19, "The address of the variable 'z' or a related expression cannot be used at this point. This is to ensure the address of the local value does not escape its scope.")
            (Error 3209, Line 29, Col 14, Line 29, Col 15, "The address of the variable 'x' or a related expression cannot be used at this point. This is to ensure the address of the local value does not escape its scope.")
            (Error 3209, Line 33, Col 14, Line 33, Col 15, "The address of the variable 'y' or a related expression cannot be used at this point. This is to ensure the address of the local value does not escape its scope.")
            (Error 3209, Line 40, Col 14, Line 40, Col 15, "The address of the variable 'x' or a related expression cannot be used at this point. This is to ensure the address of the local value does not escape its scope.")
            (Error 3209, Line 43, Col 14, Line 43, Col 15, "The address of the variable 'y' or a related expression cannot be used at this point. This is to ensure the address of the local value does not escape its scope.")
            (Error 3209, Line 52, Col 18, Line 52, Col 19, "The address of the variable 'z' or a related expression cannot be used at this point. This is to ensure the address of the local value does not escape its scope.")
            (Error 3209, Line 53, Col 10, Line 53, Col 11, "The address of the variable 'y' or a related expression cannot be used at this point. This is to ensure the address of the local value does not escape its scope.")
            (Error 3228, Line 63, Col 14, Line 63, Col 29, "The address of a value returned from the expression cannot be used at this point. This is to ensure the address of the local value does not escape its scope.")
            (Error 3228, Line 71, Col 14, Line 71, Col 29, "The address of a value returned from the expression cannot be used at this point. This is to ensure the address of the local value does not escape its scope.")
            (Error 412, Line 77, Col 13, Line 77, Col 14, "A type instantiation involves a byref type. This is not permitted by the rules of Common IL.")
            (Error 412, Line 77, Col 17, Line 77, Col 29, "A type instantiation involves a byref type. This is not permitted by the rules of Common IL.")
            (Error 421, Line 77, Col 28, Line 77, Col 29, "The address of the variable 'x' cannot be used at this point")
            (Error 425, Line 77, Col 17, Line 77, Col 29, "The type of a first-class function cannot contain byrefs")
            (Error 3209, Line 96, Col 53, Line 96, Col 54, "The address of the variable 'x' or a related expression cannot be used at this point. This is to ensure the address of the local value does not escape its scope.")
            (Error 3209, Line 108, Col 41, Line 108, Col 42, "The address of the variable 'x' or a related expression cannot be used at this point. This is to ensure the address of the local value does not escape its scope.")
            (Error 438, Line 117, Col 23, Line 117, Col 33, "Duplicate method. The method 'TestMethod' has the same name and signature as another method in type 'NegativeTests.TestNegativeOverloading'.")
            (Error 438, Line 115, Col 23, Line 115, Col 33, "Duplicate method. The method 'TestMethod' has the same name and signature as another method in type 'NegativeTests.TestNegativeOverloading'.")
            (Error 438, Line 113, Col 23, Line 113, Col 33, "Duplicate method. The method 'TestMethod' has the same name and signature as another method in type 'NegativeTests.TestNegativeOverloading'.")
            (Error 412, Line 121, Col 18, Line 121, Col 22, "A type instantiation involves a byref type. This is not permitted by the rules of Common IL.")
            (Error 412, Line 123, Col 18, Line 123, Col 23, "A type instantiation involves a byref type. This is not permitted by the rules of Common IL.")
            (Error 3301, Line 125, Col 9, Line 125, Col 14, "The function or method has an invalid return type 'byref<int> * int'. This is not permitted by the rules of Common IL.")
            (Error 412, Line 125, Col 34, Line 125, Col 39, "A type instantiation involves a byref type. This is not permitted by the rules of Common IL.")
            (Error 418, Line 125, Col 35, Line 125, Col 36, "The byref typed value 'x' cannot be used at this point")
            (Error 3301, Line 127, Col 9, Line 127, Col 14, "The function or method has an invalid return type 'byref<int> -> unit'. This is not permitted by the rules of Common IL.")
            (Error 412, Line 129, Col 14, Line 129, Col 15, "A type instantiation involves a byref type. This is not permitted by the rules of Common IL.")
            (Error 3300, Line 131, Col 17, Line 131, Col 18, "The parameter 'x' has an invalid type '(byref<int> -> unit) * int'. This is not permitted by the rules of Common IL.")
            (Error 3300, Line 133, Col 17, Line 133, Col 18, "The parameter 'x' has an invalid type 'byref<int> -> unit'. This is not permitted by the rules of Common IL.")
            (Error 3300, Line 133, Col 41, Line 133, Col 42, "The parameter 'y' has an invalid type 'byref<int> * int'. This is not permitted by the rules of Common IL.")
            (Error 3300, Line 139, Col 36, Line 139, Col 39, "The parameter 'tup' has an invalid type 'inref<int> * int'. This is not permitted by the rules of Common IL.")
            (Error 412, Line 140, Col 13, Line 140, Col 33, "A type instantiation involves a byref type. This is not permitted by the rules of Common IL.")
            (Error 3300, Line 142, Col 37, Line 142, Col 38, "The parameter 'x' has an invalid type 'byref<int> -> unit'. This is not permitted by the rules of Common IL.")
            (Error 3300, Line 144, Col 37, Line 144, Col 38, "The parameter 'x' has an invalid type 'byref<int> option'. This is not permitted by the rules of Common IL.")
            (Error 3300, Line 146, Col 17, Line 146, Col 18, "The parameter 'x' has an invalid type 'byref<int> option'. This is not permitted by the rules of Common IL.")
            (Error 412, Line 151, Col 13, Line 151, Col 14, "A type instantiation involves a byref type. This is not permitted by the rules of Common IL.")
            (Error 412, Line 151, Col 17, Line 151, Col 30, "A type instantiation involves a byref type. This is not permitted by the rules of Common IL.")
            (Error 3301, Line 154, Col 9, Line 154, Col 15, "The function or method has an invalid return type 'byref<int> -> unit'. This is not permitted by the rules of Common IL.")
            (Error 412, Line 155, Col 9, Line 155, Col 22, "A type instantiation involves a byref type. This is not permitted by the rules of Common IL.")
            (Error 412, Line 158, Col 13, Line 158, Col 14, "A type instantiation involves a byref type. This is not permitted by the rules of Common IL.")
            (Error 412, Line 160, Col 13, Line 160, Col 26, "A type instantiation involves a byref type. This is not permitted by the rules of Common IL.")
            (Error 412, Line 165, Col 9, Line 165, Col 22, "A type instantiation involves a byref type. This is not permitted by the rules of Common IL.")
            (Error 412, Line 169, Col 13, Line 169, Col 14, "A type instantiation involves a byref type. This is not permitted by the rules of Common IL.")
            (Error 412, Line 169, Col 17, Line 169, Col 28, "A type instantiation involves a byref type. This is not permitted by the rules of Common IL.")
            (Error 3301, Line 172, Col 9, Line 172, Col 15, "The function or method has an invalid return type 'int -> byref<int> -> unit'. This is not permitted by the rules of Common IL.")
            (Error 412, Line 173, Col 9, Line 173, Col 20, "A type instantiation involves a byref type. This is not permitted by the rules of Common IL.")
            (Error 412, Line 176, Col 13, Line 176, Col 14, "A type instantiation involves a byref type. This is not permitted by the rules of Common IL.")
            (Error 412, Line 178, Col 13, Line 178, Col 24, "A type instantiation involves a byref type. This is not permitted by the rules of Common IL.")
            (Error 412, Line 183, Col 9, Line 183, Col 20, "A type instantiation involves a byref type. This is not permitted by the rules of Common IL.")
            (Error 412, Line 187, Col 13, Line 187, Col 14, "A type instantiation involves a byref type. This is not permitted by the rules of Common IL.")
            (Error 412, Line 187, Col 17, Line 187, Col 32, "A type instantiation involves a byref type. This is not permitted by the rules of Common IL.")
            (Error 425, Line 187, Col 17, Line 187, Col 32, "The type of a first-class function cannot contain byrefs")
            (Error 412, Line 191, Col 13, Line 191, Col 14, "A type instantiation involves a byref type. This is not permitted by the rules of Common IL.")
            (Error 412, Line 193, Col 13, Line 193, Col 28, "A type instantiation involves a byref type. This is not permitted by the rules of Common IL.")
            (Error 412, Line 198, Col 9, Line 198, Col 24, "A type instantiation involves a byref type. This is not permitted by the rules of Common IL.")
            (Error 3301, Line 201, Col 9, Line 201, Col 15, "The function or method has an invalid return type 'byref<int> * int'. This is not permitted by the rules of Common IL.")
            (Error 412, Line 203, Col 10, Line 203, Col 15, "A type instantiation involves a byref type. This is not permitted by the rules of Common IL.")
            (Error 421, Line 203, Col 11, Line 203, Col 12, "The address of the variable 'x' cannot be used at this point")
            (Error 412, Line 206, Col 9, Line 206, Col 18, "A type instantiation involves a byref type. This is not permitted by the rules of Common IL.")
            (Error 412, Line 210, Col 13, Line 210, Col 14, "A type instantiation involves a byref type. This is not permitted by the rules of Common IL.")
            (Error 412, Line 210, Col 17, Line 210, Col 26, "A type instantiation involves a byref type. This is not permitted by the rules of Common IL.")
        ]

    // SOURCE=Migrated03.fs SCFLAGS="--test:ErrorRanges"                                  # Migrated03.fs
    [<Theory; FileInlineData("MigratedTest03.fs")>]
    let``MigratedTest03_fs`` compilation =
        let csharpLib =
            CSharpFromPath (__SOURCE_DIRECTORY__ ++ "MigratedTest03CSharpLib.cs")
            |> withName "CSharpLib3"

        compilation
        |> getCompilation
        |> withReferences [ csharpLib ]
        |> withOptions ["--nowarn:3370"]
        |> compileExeAndRun
        |> shouldSucceed

    // SOURCE=E_Migrated03.fs SCFLAGS="--test:ErrorRanges"                                # E_Migrated03.fs
    [<Theory; FileInlineData("E_MigratedTest03.fs")>]
    let``E_Migrated03_fs`` compilation =
        let csharpLib =
            CSharpFromPath (__SOURCE_DIRECTORY__ ++ "MigratedTest03CSharpLib.cs")
            |> withName "CSharpLib3"

        compilation
        |> getCompilation
        |> asExe
        |> withReferences [ csharpLib ]
        |> withNoWarn 52
        |> compile
        |> shouldFail
        |> withDiagnostics [
            (Error 3237, Line 23, Col 18, Line 23, Col 28, "Cannot call the byref extension method 'Test2. 'this' parameter requires the value to be mutable or a non-readonly byref type.")
            (Error 1, Line 24, Col 9, Line 24, Col 11, "Type mismatch. Expecting a
    'byref<DateTime>'    
but given a
    'inref<DateTime>'    
The type 'ByRefKinds.InOut' does not match the type 'ByRefKinds.In'")
            (Error 3237, Line 28, Col 9, Line 28, Col 20, "Cannot call the byref extension method 'Change. 'this' parameter requires the value to be mutable or a non-readonly byref type.")
            (Error 3237, Line 33, Col 19, Line 33, Col 30, "Cannot call the byref extension method 'Test2. 'this' parameter requires the value to be mutable or a non-readonly byref type.")
            (Error 3237, Line 39, Col 9, Line 39, Col 21, "Cannot call the byref extension method 'Change. 'this' parameter requires the value to be mutable or a non-readonly byref type.")
            (Error 3239, Line 43, Col 17, Line 43, Col 29, "Cannot partially apply the extension method 'NotChange' because the first parameter is a byref type.")
            (Error 3239, Line 44, Col 17, Line 44, Col 24, "Cannot partially apply the extension method 'Test' because the first parameter is a byref type.")
            (Error 3239, Line 45, Col 17, Line 45, Col 26, "Cannot partially apply the extension method 'Change' because the first parameter is a byref type.")
            (Error 3239, Line 46, Col 17, Line 46, Col 25, "Cannot partially apply the extension method 'Test2' because the first parameter is a byref type.")
        ]

    [<Theory; FileInlineData("TryGetValue.fs")>]
    let``TryGetValue_fs`` compilation =
        compilation
        |> getCompilation
        |> withPrelude |> compileExeAndRun |> shouldSucceed

    [<Theory; FileInlineData("CompareExchange.fs")>]
    let``CompareExchange_fs`` compilation =
        compilation
        |> getCompilation
        |> withPrelude
        |> withOptions ["--nowarn:3370"]
        |> compileExeAndRun
        |> shouldSucceed

    [<Theory; FileInlineData("ByRefParam.fs")>]
    let``ByRefParam_fs`` compilation =
        compilation
        |> getCompilation
        |> verifyCompileAndRun |> shouldSucceed

    [<Theory; FileInlineData("ByRefParam_ExplicitOutAttribute.fs")>]
    let``ByRefParam_ExplicitOutAttribute_fs`` compilation =
        compilation
        |> getCompilation
        |> withPrelude
        |> withOptions ["--nowarn:3370"] |> compileExeAndRun |> shouldSucceed

    [<Theory; FileInlineData("ByRefParam_ExplicitInAttribute.fs")>]
    let``ByRefParam_ExplicitInAttribute_fs`` compilation =
        compilation
        |> getCompilation
        |> verifyCompileAndRun |> shouldSucceed

    [<Theory; FileInlineData("ByRefReturn.fs")>]
    let``ByRefReturn_fs`` compilation =
        compilation
        |> getCompilation
        |> verifyCompileAndRun
        |> shouldSucceed

    [<Theory; FileInlineData("Slot_ByRefReturn.fs")>]
    let``Slot_ByRefReturn_fs`` compilation =
        compilation
        |> getCompilation
        |> verifyCompileAndRun
        |> shouldSucceed

    [<Theory; FileInlineData("InRefReturn.fs")>]
    let``InRefReturn_fs`` compilation =
        compilation
        |> getCompilation
        |> verifyCompileAndRun
        |> shouldSucceed

    [<Theory; FileInlineData("Slot_InRefReturn.fs")>]
    let``Slot_InRefReturn_fs`` compilation =
        compilation
        |> getCompilation
        |> verifyCompileAndRun
        |> shouldSucceed

    [<Theory; FileInlineData("OutRefParam.fs")>]
    let``OutRefParam_fs`` compilation =
        compilation
        |> getCompilation
        |> verifyCompileAndRun
        |> shouldSucceed

    [<Theory; FileInlineData("OutRefParam_ExplicitOutAttribute.fs")>]
    let``OutRefParam_ExplicitOutAttribute_fs`` compilation =
        compilation
        |> getCompilation
        |> verifyCompileAndRun
        |> shouldSucceed

    [<Theory; FileInlineData("Slot_OutRefParam.fs")>]
    let``Slot_OutRefParam_fs`` compilation =
        compilation
        |> getCompilation
        |> verifyCompileAndRun
        |> shouldSucceed

    [<Theory; FileInlineData("ByRefParam_OverloadedTest_ExplicitOutAttribute.fs")>]
    let``ByRefParam_OverloadedTest_ExplicitOutAttribute_fs`` compilation =
        compilation
        |> getCompilation
        |> verifyCompileAndRun
        |> shouldSucceed

    [<Theory; FileInlineData("OutRefParam_Overloaded_ExplicitOutAttribute.fs")>]
    let``OutRefParam_Overloaded_ExplicitOutAttribute_fs`` compilation =
        compilation
        |> getCompilation
        |> verifyCompileAndRun
        |> shouldSucceed

    [<Theory; FileInlineData("OutRefParam_Overloaded.fs")>]
    let``OutRefParam_Overloaded_fs`` compilation =
        compilation
        |> getCompilation
        |> verifyCompileAndRun
        |> shouldSucceed

    [<Theory; FileInlineData("InRefParam_ExplicitInAttribute.fs")>]
    let``InRefParam_ExplicitInAttribute_fs`` compilation =
        compilation
        |> getCompilation
        |> verifyCompileAndRun
        |> shouldSucceed

    [<Theory; FileInlineData("InRefParam_ExplicitInAttributeDateTime.fs")>]
    let``InRefParam_ExplicitInAttributeDateTime_fs`` compilation =
        compilation
        |> getCompilation
        |> verifyCompileAndRun
        |> shouldSucceed

    [<Theory; FileInlineData("InRefParam.fs")>]
    let``InRefParam`` compilation =
        compilation
        |> getCompilation
        |> verifyCompileAndRun
        |> shouldSucceed

    [<Theory; FileInlineData("InRefParamOverload_ExplicitAddressOfAtCallSite.fs")>]
    let``InRefParamOverload_ExplicitAddressOfAtCallSite`` compilation =
        compilation
        |> getCompilation
        |> withNoWarn 52
        |> verifyCompileAndRun
        |> shouldSucceed

    [<Theory; FileInlineData("InRefParamOverload_ImplicitAddressOfAtCallSite.fs")>]
    let``InRefParamOverload_ImplicitAddressOfAtCallSite`` compilation =
        compilation
        |> getCompilation
        |> withNoWarn 52
        |> verifyCompileAndRun
        |> shouldSucceed

    [<Theory; FileInlineData("InRefParamOverload_ImplicitAddressOfAtCallSite2.fs")>]
    let``InRefParamOverload_ImplicitAddressOfAtCallSite2`` compilation =
        compilation
        |> getCompilation
        |> withNoWarn 52
        |> verifyCompileAndRun
        |> shouldSucceed

    // TODO: Delete this, move into feature branch, or finish this. See: https://github.com/dotnet/fsharp/pull/7989#discussion_r369841104
#if IMPLICIT_ADDRESS_OF
    module FeatureImplicitAddressOf =
        [<Theory; Directory(__SOURCE_DIRECTORY__ + "/ImplicitAddressOf", Includes=[|"InRefParam_DateTime.fs"|])>]
        let``InRefParam_DateTime`` compilation =
            compilation |> verifyCompileAndRun |> shouldSucceed
            
        [<Theory; Directory(__SOURCE_DIRECTORY__ + "/ImplicitAddressOf", Includes=[|"InRefParam_DateTime_ImplicitAddressOfAtCallSite.fs"|])>]
        let``InRefParam_DateTime_ImplicitAddressOfAtCallSite`` compilation =
            compilation |> verifyCompileAndRun |> shouldSucceed
            
        [<Theory; Directory(__SOURCE_DIRECTORY__ + "/ImplicitAddressOf", Includes=[|"InRefParam_DateTime_ImplicitAddressOfAtCallSite2.fs"|])>]
        let``InRefParam_DateTime_ImplicitAddressOfAtCallSite2`` compilation =
            compilation |> verifyCompileAndRun |> shouldSucceed
            
            
        [<Theory; Directory(__SOURCE_DIRECTORY__ + "/ImplicitAddressOf", Includes=[|"InRefParam_DateTime_ImplicitAddressOfAtCallSite3.fs"|])>]
        let``InRefParam_DateTime_ImplicitAddressOfAtCallSite3`` compilation =
            compilation |> verifyCompileAndRun |> shouldSucceed
            
        [<Theory; Directory(__SOURCE_DIRECTORY__ + "/ImplicitAddressOf", Includes=[|"InRefParam_DateTime_ImplicitAddressOfAtCallSite4.fs"|])>]
        let``InRefParam_DateTime_ImplicitAddressOfAtCallSite4`` compilation =
            compilation |> verifyCompileAndRun |> shouldSucceed
#endif

    [<Theory; FileInlineData("InRefParam_Generic_ExplicitAddressOfAttCallSite1.fs")>]
    let``InRefParam_Generic_ExplicitAddressOfAttCallSite1`` compilation =
        compilation
        |> getCompilation
        |> verifyCompileAndRun
        |> shouldSucceed

    [<Theory; FileInlineData("InRefParam_Generic_ExplicitAddressOfAttCallSite2.fs")>]
    let``InRefParam_Generic_ExplicitAddressOfAttCallSite2`` compilation =
        compilation
        |> getCompilation
        |> verifyCompileAndRun
        |> shouldSucceed

    module ByrefReturn =
        [<Theory; Directory(__SOURCE_DIRECTORY__, "ByrefReturn", Includes=[|"TestImmediateReturn.fs"|])>]
        let``TestImmediateReturn`` compilation =
            compilation |> verifyCompileAndRun |> shouldSucceed

        [<Theory; Directory(__SOURCE_DIRECTORY__, "ByrefReturn", Includes=[|"TestMatchReturn.fs"|])>]
        let``TestMatchReturn`` compilation =
            compilation |> verifyCompileAndRun |> shouldSucceed

        [<Theory; Directory(__SOURCE_DIRECTORY__, "ByrefReturn", Includes=[|"TestConditionalReturn.fs"|])>]
        let``TestConditionalReturn`` compilation =
            compilation |> verifyCompileAndRun |> shouldSucceed

        [<Theory; Directory(__SOURCE_DIRECTORY__, "ByrefReturn", Includes=[|"TestTryWithReturn.fs"|])>]
        let``TestTryWithReturn`` compilation =
            compilation |> verifyCompileAndRun |> shouldSucceed

        [<Theory; Directory(__SOURCE_DIRECTORY__, "ByrefReturn", Includes=[|"TestTryFinallyReturn.fs"|])>]
        let``TestTryFinallyReturn`` compilation =
            compilation |> verifyCompileAndRun |> shouldSucceed

        [<Theory; Directory(__SOURCE_DIRECTORY__, "ByrefReturn", Includes=[|"TestOneArgument.fs"|])>]
        let``TestOneArgument`` compilation =
            compilation |> verifyCompileAndRun |> shouldSucceed

        [<Theory; Directory(__SOURCE_DIRECTORY__, "ByrefReturn", Includes=[|"TestTwoArguments.fs"|])>]
        let``TestTwoArguments`` compilation =
            compilation |> verifyCompileAndRun |> shouldSucceed

        [<Theory; Directory(__SOURCE_DIRECTORY__, "ByrefReturn", Includes=[|"TestRecordParam.fs"|])>]
        let``TestRecordParam`` compilation =
            compilation |> verifyCompileAndRun |> shouldSucceed

        [<Theory; Directory(__SOURCE_DIRECTORY__, "ByrefReturn", Includes=[|"TestRecordParam2.fs"|])>]
        let``TestRecordParam2`` compilation =
            compilation |> verifyCompileAndRun |> shouldSucceed

        [<Theory; Directory(__SOURCE_DIRECTORY__, "ByrefReturn", Includes=[|"TestClassParamMutableField.fs"|])>]
        let``TestClassParamMutableField`` compilation =
            compilation |> verifyCompileAndRun |> shouldSucceed

        [<Theory; Directory(__SOURCE_DIRECTORY__, "ByrefReturn", Includes=[|"TestArrayParam.fs"|])>]
        let``TestArrayParam`` compilation =
            compilation |> verifyCompileAndRun |> shouldSucceed

        [<Theory; Directory(__SOURCE_DIRECTORY__, "ByrefReturn", Includes=[|"TestStructParam.fs"|])>]
        let``TestStructParam`` compilation =
            compilation |> verifyCompileAndRun |> shouldSucceed

        [<Theory; Directory(__SOURCE_DIRECTORY__, "ByrefReturn", Includes=[|"TestInterfaceMethod.fs"|])>]
        let``TestInterfaceMethod`` compilation =
            compilation |> verifyCompileAndRun |> shouldSucceed

        [<Theory; Directory(__SOURCE_DIRECTORY__, "ByrefReturn", Includes=[|"TestInterfaceProperty.fs"|])>]
        let``TestInterfaceProperty`` compilation =
            compilation |> verifyCompileAndRun |> shouldSucceed

        [<Theory; Directory(__SOURCE_DIRECTORY__, "ByrefReturn", Includes=[|"TestDelegateMethod.fs"|])>]
        let``TestDelegateMethod`` compilation =
            compilation |> verifyCompileAndRun |> shouldSucceed

        [<Theory; Directory(__SOURCE_DIRECTORY__, "ByrefReturn", Includes=[|"TestBaseCall.fs"|])>]
        let``TestBaseCall`` compilation =
            compilation |> withNoWarn 988 |> verifyCompileAndRun |> shouldSucceed

        [<Theory; Directory(__SOURCE_DIRECTORY__, "ByrefReturn", Includes=[|"TestDelegateMethod2.fs"|])>]
        let``TestDelegateMethod2`` compilation =
            compilation |> verifyCompileAndRun |> shouldSucceed

    module ByrefReturnMember =
        [<Theory; Directory(__SOURCE_DIRECTORY__, "ByrefReturnMember", Includes=[|"TestImmediateReturn.fs"|])>]
        let``TestImmediateReturn`` compilation =
            compilation |> verifyCompileAndRun |> shouldSucceed

        [<Theory; Directory(__SOURCE_DIRECTORY__, "ByrefReturnMember", Includes=[|"TestMatchReturn.fs"|])>]
        let``TestMatchReturn`` compilation =
            compilation |> verifyCompileAndRun |> shouldSucceed

        [<Theory; Directory(__SOURCE_DIRECTORY__, "ByrefReturnMember", Includes=[|"TestConditionalReturn.fs"|])>]
        let``TestConditionalReturn`` compilation =
            compilation |> verifyCompileAndRun |> shouldSucceed

        [<Theory; Directory(__SOURCE_DIRECTORY__, "ByrefReturnMember", Includes=[|"TestTryWithReturn.fs"|])>]
        let``TestTryWithReturn`` compilation =
            compilation |> verifyCompileAndRun |> shouldSucceed

        [<Theory; Directory(__SOURCE_DIRECTORY__, "ByrefReturnMember", Includes=[|"TestOneArgument.fs"|])>]
        let``TestOneArgument`` compilation =
            compilation |> verifyCompileAndRun |> shouldSucceed

        [<Theory; Directory(__SOURCE_DIRECTORY__, "ByrefReturnMember", Includes=[|"TestOneArgumentInRefReturned.fs"|])>]
        let``TestOneArgumentInRefReturned`` compilation =
            compilation |> verifyCompileAndRun |> shouldSucceed

        [<Theory; Directory(__SOURCE_DIRECTORY__, "ByrefReturnMember", Includes=[|"TestOneArgumentOutRef.fs"|])>]
        let``TestOneArgumentOutRef`` compilation =
            compilation |> verifyCompileAndRun |> shouldSucceed

        [<Theory; Directory(__SOURCE_DIRECTORY__, "ByrefReturnMember", Includes=[|"TestTwoArguments.fs"|])>]
        let``TestTwoArguments`` compilation =
            compilation |> verifyCompileAndRun |> shouldSucceed

        [<Theory; Directory(__SOURCE_DIRECTORY__, "ByrefReturnMember", Includes=[|"TestRecordParam.fs"|])>]
        let``TestRecordParam`` compilation =
            compilation |> verifyCompileAndRun |> shouldSucceed

        [<Theory; Directory(__SOURCE_DIRECTORY__, "ByrefReturnMember", Includes=[|"TestRecordParam2.fs"|])>]
        let``TestRecordParam2`` compilation =
            compilation |> verifyCompileAndRun |> shouldSucceed

        [<Theory; Directory(__SOURCE_DIRECTORY__, "ByrefReturnMember", Includes=[|"TestClassParamMutableField.fs"|])>]
        let``TestClassParamMutableField`` compilation =
            compilation |> verifyCompileAndRun |> shouldSucceed

        [<Theory; Directory(__SOURCE_DIRECTORY__, "ByrefReturnMember", Includes=[|"TestArrayParam.fs"|])>]
        let``TestArrayParam`` compilation =
            compilation |> verifyCompileAndRun |> shouldSucceed

        [<Theory; Directory(__SOURCE_DIRECTORY__, "ByrefReturnMember", Includes=[|"TestArrayParam.fs"|])>]
        let``TestStructParam`` compilation =
            compilation |> verifyCompileAndRun |> shouldSucceed

        [<Theory; Directory(__SOURCE_DIRECTORY__, "ByrefReturnMember", Includes=[|"TestInterfaceMethod.fs"|])>]
        let``TestInterfaceMethod`` compilation =
            compilation |> verifyCompileAndRun |> shouldSucceed

        [<Theory; Directory(__SOURCE_DIRECTORY__, "ByrefReturnMember", Includes=[|"TestInterfaceProperty.fs"|])>]
        let``TestInterfaceProperty`` compilation =
            compilation |> verifyCompileAndRun |> shouldSucceed

        [<Theory; Directory(__SOURCE_DIRECTORY__, "ByrefReturnMember", Includes=[|"TestDelegateMethod.fs"|])>]
        let``TestDelegateMethod`` compilation =
            compilation |> verifyCompileAndRun |> shouldSucceed

        [<Theory; Directory(__SOURCE_DIRECTORY__, "ByrefReturnMember", Includes=[|"TestBaseCall.fs"|])>]
        let``TestBaseCall`` compilation =
            compilation |> withNoWarn 988 |> verifyCompileAndRun |> shouldSucceed

        [<Theory; Directory(__SOURCE_DIRECTORY__, "ByrefReturnMember", Includes=[|"TestDelegateMethod2.fs"|])>]
        let``TestDelegateMethod2`` compilation =
            compilation |> verifyCompileAndRun |> shouldSucceed

        [<Theory; Directory(__SOURCE_DIRECTORY__, "ByrefReturnMember", Includes=[|"ByRefExtensionMethods1.fs"|])>]
        let``ByRefExtensionMethods1`` compilation =
            compilation |> withNoWarn 52 |> verifyCompileAndRun |> shouldSucceed

        // [<Theory; Directory(__SOURCE_DIRECTORY__, "ByrefReturnMember", Includes=[|"ByRefExtensionMethodsOverloading.fs"|])>]
        // let``ByRefExtensionMethodsOverloading`` compilation =
        //     compilation |> verifyCompileAndRun |> shouldSucceed

        [<Theory; Directory(__SOURCE_DIRECTORY__, "ByrefReturnMember", Includes=[|"TestReadOnlyAddressOfStaticField.fs"|])>]
        let``TestReadOnlyAddressOfStaticField`` compilation =
            compilation |> verifyCompileAndRun |> shouldSucceed

        [<Theory; Directory(__SOURCE_DIRECTORY__, "ByrefReturnMember", Includes=[|"TestAssignToReturnByref.fs"|])>]
        let``TestAssignToReturnByref`` compilation =
            compilation |> withNoWarn 52 |> verifyCompileAndRun |> shouldSucceed

        [<Theory; Directory(__SOURCE_DIRECTORY__, "ByrefReturnMember", Includes=[|"TestAssignToReturnByref2.fs"|])>]
        let``TestAssignToReturnByref2`` compilation =
            compilation |> withNoWarn 52 |> verifyCompileAndRun |> shouldSucceed

        [<Theory; Directory(__SOURCE_DIRECTORY__, "ByrefReturnMember", Includes=[|"BaseCallByref.fs"|])>]
        let``BaseCallByref`` compilation =
            compilation |> withNoWarn 988 |> verifyCompileAndRun |> shouldSucceed

        [<Theory; Directory(__SOURCE_DIRECTORY__, "ByrefReturnMember", Includes=[|"Bug820.fs"|])>]
        let``Bug820`` compilation =
            compilation |> verifyCompileAndRun |> shouldSucceed

        [<Theory; Directory(__SOURCE_DIRECTORY__, "ByrefReturnMember", Includes=[|"Bug820b.fs"|])>]
        let``Bug820b`` compilation =
            compilation |> withNoWarn 988 |> verifyCompileAndRun |> shouldSucceed

        [<Theory; Directory(__SOURCE_DIRECTORY__, "ByrefReturnMember", Includes=[|"TestNameModuleGeneric.fs"|])>]
        let``TestNameModuleGeneric`` compilation =
            compilation |> verifyCompileAndRun |> shouldSucceed

        [<Theory; Directory(__SOURCE_DIRECTORY__, "ByrefReturnMember", Includes=[|"TestNameModuleNonGeneric.fs"|])>]
        let``TestNameModuleNonGeneric`` compilation =
            compilation |> verifyCompileAndRun |> shouldSucceed

        [<Theory; Directory(__SOURCE_DIRECTORY__, "ByrefReturnMember", Includes=[|"TestNameModuleNonGenericSubsume.fs"|])>]
        let``TestNameModuleNonGenericSubsume`` compilation =
            compilation |> verifyCompileAndRun |> shouldSucceed

        [<Theory; Directory(__SOURCE_DIRECTORY__, "ByrefReturnMember", Includes=[|"GenericTestNameRecursive.fs"|])>]
        let``GenericTestNameRecursive`` compilation =
            compilation |> verifyCompileAndRun |> shouldSucceed

        [<Theory; Directory(__SOURCE_DIRECTORY__, "ByrefReturnMember", Includes=[|"NonGenericTestNameRecursiveInClass.fs"|])>]
        let``NonGenericTestNameRecursiveInClass`` compilation =
            compilation |> verifyCompileAndRun |> shouldSucceed

        [<Theory; Directory(__SOURCE_DIRECTORY__, "ByrefReturnMember", Includes=[|"NonGenericTestNameRecursiveInClassSubsume.fs"|])>]
        let``NonGenericTestNameRecursiveInClassSubsume`` compilation =
            compilation |> verifyCompileAndRun |> shouldSucceed

        [<Theory; Directory(__SOURCE_DIRECTORY__, "ByrefReturnMember", Includes=[|"StaticGenericTestNameRecursiveInClass.fs"|])>]
        let``StaticGenericTestNameRecursiveInClass`` compilation =
            compilation |> verifyCompileAndRun |> shouldSucceed

        [<Theory; Directory(__SOURCE_DIRECTORY__, "ByrefReturnMember", Includes=[|"StaticNonGenericTestNameRecursiveInClass.fs"|])>]
        let``StaticNonGenericTestNameRecursiveInClass`` compilation =
            compilation |> verifyCompileAndRun |> shouldSucceed

        [<Theory; Directory(__SOURCE_DIRECTORY__, "ByrefReturnMember", Includes=[|"TestInRefMutation.fs"|])>]
        let``TestInRefMutation`` compilation =
            compilation |> withNoWarn 52 |> withNoWarn 20 |> verifyCompileAndRun |> shouldSucceed

        [<Theory; Directory(__SOURCE_DIRECTORY__, "ByrefReturnMember", Includes=[|"MutateInRef3.fs"|])>]
        let``MutateInRef3`` compilation =
            compilation |> verifyCompileAndRun |> shouldSucceed

        [<Theory; Directory(__SOURCE_DIRECTORY__, "ByrefReturnMember", Includes=[|"MatrixOfTests.fs"|])>]
        let``MatrixOfTests`` compilation =
            compilation |> withNoWarn 988 |> verifyCompileAndRun |> shouldSucceed

        [<Theory; Directory(__SOURCE_DIRECTORY__, "ByrefReturnMember", Includes=[|"TestStructRecord.fs"|])>]
        let``TestStructRecord`` compilation =
            compilation |> withNoWarn 988 |> withNoWarn 3560 |> verifyCompileAndRun |> shouldSucceed

    [<Theory; FileInlineData("NoTailcallToByrefsWithModReq.fs")>]
    let``NoTailcallToByrefsWithModReq`` compilation =
        compilation
        |> getCompilation
        |> withNoWarn 20
        |> verifyCompileAndRun
        |> shouldSucceed

    [<Theory; FileInlineData("E_CantTakeAddressOfExpressionReturningReferenceType.fs")>]
    let``E_CantTakeAddressOfExpressionReturningReferenceType`` compilation =
        compilation
        |> getCompilation
        |> asExe
        |> compile
        |> shouldFail
        |> withDiagnostics [
            (Error 3236, Line 15, Col 17, Line 15, Col 32, "Cannot take the address of the value returned from the expression. Assign the returned value to a let-bound value before taking the address.")
            (Error 1, Line 15, Col 17, Line 15, Col 32, "Type mismatch. Expecting a
    'byref<float array>'    
but given a
    'inref<float array>'    
The type 'ByRefKinds.InOut' does not match the type 'ByRefKinds.In'")
            (Error 3236, Line 20, Col 17, Line 20, Col 25, "Cannot take the address of the value returned from the expression. Assign the returned value to a let-bound value before taking the address.")
        ]



    [<Fact>]
    let ``E_WriteToInRef`` () =
        FSharp """let f1 (x: inref<int>) = x <- 1"""
        |> asExe
        |> compile
        |> shouldFail
        |> withDiagnostics [
            (Error 3224, Line 1, Col 26, Line 1, Col 32, "The byref pointer is readonly, so this write is not permitted.")
        ]

    [<Fact>]
    let ``E_WriteToInRefStructInner`` () =
        FSharp """let f1 (x: inref<S>) = x.X <- 1"""
        |> asExe
        |> compile
        |> shouldFail
        |> withDiagnostics [
            (Error 39, Line 1, Col 18, Line 1, Col 19, "The type 'S' is not defined.")
            (Error 72, Line 1, Col 24, Line 1, Col 27, "The type of this expression could not be inferred before accessing its members. Add a type annotation, e.g. (expr: SomeType), to constrain the type before this point.")
        ]

    [<Fact>]
    let ``E_InRefToByRef`` () =
        FSharp """
let f1 (x: byref<'T>) = 1
let f2 (x: inref<'T>) = f1 &x    // not allowed 
"""
        |> asExe
        |> compile
        |> shouldFail
        |> withDiagnostics [
            (Error 1, Line 3, Col 28, Line 3, Col 30, "Type mismatch. Expecting a
    'byref<'T>'    
but given a
    'inref<'T>'    
The type 'ByRefKinds.InOut' does not match the type 'ByRefKinds.In'")
        ]

    [<Fact>]
    let ``E_InRefToOutRef`` () =
        FSharp """
let f1 (x: outref<'T>) = 1
let f2 (x: inref<'T>) = f1 &x     // not allowed
"""
        |> asExe
        |> compile
        |> shouldFail
        |> withDiagnostics [
            (Error 1, Line 3, Col 28, Line 3, Col 30, "Type mismatch. Expecting a
    'outref<'T>'    
but given a
    'inref<'T>'    
The type 'ByRefKinds.Out' does not match the type 'ByRefKinds.In'")
        ]

    [<Fact>]
    let ``E_InRefToByRefClassMethod`` () =
        FSharp """
type C() = 
    static member f1 (x: byref<'T>) = 1
let f2 (x: inref<'T>) = C.f1 &x // not allowed
"""
        |> asExe
        |> compile
        |> shouldFail
        |> withDiagnostics [
            (Error 1, Line 4, Col 30, Line 4, Col 32, "Type mismatch. Expecting a
    'byref<'T>'    
but given a
    'inref<'T>'    
The type 'ByRefKinds.InOut' does not match the type 'ByRefKinds.In'")
        ]

    [<Fact>]
    let ``E_InRefToOutRefClassMethod`` () =
        FSharp """
type C() = 
    static member f1 (x: byref<'T>) = 1
let f2 (x: inref<'T>) = C.f1 &x // not allowed
"""
        |> asExe
        |> compile
        |> shouldFail
        |> withDiagnostics [
            (Error 1, Line 4, Col 30, Line 4, Col 32, "Type mismatch. Expecting a
    'byref<'T>'    
but given a
    'inref<'T>'    
The type 'ByRefKinds.InOut' does not match the type 'ByRefKinds.In'")
        ]

    [<Fact>]
    let ``E_InRefToByRefClassMethod2`` () =
        FSharp """
type C() = 
    static member f1 (x: byref<'T>) = 1
let f2 (x: inref<'T>) = C.f1(&x) // not allowed
"""
        |> asExe
        |> compile
        |> shouldFail
        |> withDiagnostics [
            (Error 1, Line 4, Col 30, Line 4, Col 32, "Type mismatch. Expecting a
    'byref<'T>'    
but given a
    'inref<'T>'    
The type 'ByRefKinds.InOut' does not match the type 'ByRefKinds.In'")
        ]

    [<Fact>]
    let ``E_InRefToOutRefClassMethod2`` () =
        FSharp """
type C() = 
    static member f1 (x: outref<'T>) = 1 // not allowed (not yet)
let f2 (x: inref<'T>) = C.f1(&x) // not allowed
"""
        |> asExe
        |> compile
        |> shouldFail
        |> withDiagnostics [
            (Error 1, Line 4, Col 30, Line 4, Col 32, "Type mismatch. Expecting a
    'outref<'T>'    
but given a
    'inref<'T>'    
The type 'ByRefKinds.Out' does not match the type 'ByRefKinds.In'")
        ]

    [<Fact>]
    let ``E_UseOfLibraryOnly`` () =
        FSharp """
type C() = 
    static member f1 (x: byref<'T, 'U>) = 1
"""
        |> asExe
        |> compile
        |> shouldFail
        |> withDiagnostics [
            (Error 1204, Line 3, Col 26, Line 3, Col 39, "This construct is for use in the FSharp.Core library and should not be used directly")
        ]

    [<Fact>]
    let ``E_CantTakeAddress`` () =
        FSharp """
let test1 () =
    let x = &1 // not allowed
    let y = &2 // not allowed
    x + y

let test2_helper (x: byref<int>) = x
let test2 () =
    let mutable x = 1
    let y = &test2_helper &x // not allowed
    ()
"""
        |> asExe
        |> compile
        |> shouldFail
        |> withDiagnostics [
            (Error 3236, Line 3, Col 13, Line 3, Col 15, "Cannot take the address of the value returned from the expression. Assign the returned value to a let-bound value before taking the address.");
            (Error 3236, Line 4, Col 13, Line 4, Col 15, "Cannot take the address of the value returned from the expression. Assign the returned value to a let-bound value before taking the address.");
            (Error 3236, Line 10, Col 13, Line 10, Col 29, "Cannot take the address of the value returned from the expression. Assign the returned value to a let-bound value before taking the address.")
        ]

    [<Fact>]
    let ``E_InRefParam_DateTime`` () =
        FSharp """
type C() = 
    static member M(x: inref<System.DateTime>) = x
let w = System.DateTime.Now
let v =  C.M(w) // not allowed
check "cweweoiwe51btw" v w
"""
        |> asExe
        |> compile
        |> shouldFail
        |> withDiagnostics [
            (Error 1, Line 5, Col 14, Line 5, Col 15, "This expression was expected to have type
    'inref<System.DateTime>'    
but here has type
    'System.DateTime'    ");
            (Error 39, Line 6, Col 1, Line 6, Col 6, "The value or constructor 'check' is not defined. Maybe you want one of the following:
   Checked
   Unchecked")
        ]

    [<Fact>]
    let ``E_ExtensionMethodOnByrefType`` () =
        FSharp """
type byref<'T> with
    member this.Test() = 1

type inref<'T> with
    member this.Test() = 1

type outref<'T> with
    member this.Test() = 1
"""
        |> asExe
        |> compile
        |> shouldFail
        |> withDiagnostics [
            (Error 3238, Line 2, Col 6, Line 2, Col 11, "Byref types are not allowed to have optional type extensions.")
            (Error 3238, Line 5, Col 6, Line 5, Col 11, "Byref types are not allowed to have optional type extensions.")
            (Error 3238, Line 8, Col 6, Line 8, Col 12, "Byref types are not allowed to have optional type extensions.")
        ]


    // SOURCE=E_ByrefAsArrayElement.fs SCFLAGS="--test:ErrorRanges"                       # E_ByrefAsArrayElement.fs
    [<Theory; FileInlineData("E_ByrefAsArrayElement.fs")>]
    let``E_ByrefAsArrayElement_fs`` compilation =
        compilation
        |> getCompilation
        |> asExe
        |> compile
        |> shouldFail
        |> withDiagnostics [
            (Error 3300, Line 5, Col 18, Line 5, Col 19, "The parameter 'f' has an invalid type 'byref<int> -> 'a'. This is not permitted by the rules of Common IL.")
            (Error 424, Line 7, Col 6, Line 7, Col 13, "The address of an array element cannot be used at this point")
            (Error 412, Line 9, Col 19, Line 9, Col 20, "A type instantiation involves a byref type. This is not permitted by the rules of Common IL.")
            (Error 412, Line 11, Col 19, Line 11, Col 20, "A type instantiation involves a byref type. This is not permitted by the rules of Common IL.")
        ]

    // SOURCE=E_ByrefAsGenericArgument01.fs SCFLAGS="--test:ErrorRanges"                  # E_ByrefAsGenericArgument01.fs
    [<Theory; FileInlineData("E_ByrefAsGenericArgument01.fs")>]
    let``E_ByrefAsGenericArgument01_fs`` compilation =
        compilation
        |> getCompilation
        |> asExe
        |> compile
        |> shouldFail
        |> withDiagnostics [
            (Error 431, Line 9, Col 5, Line 9, Col 9, "A byref typed value would be stored here. Top-level let-bound byref values are not permitted.")
            (Error 412, Line 9, Col 5, Line 9, Col 9, "A type instantiation involves a byref type. This is not permitted by the rules of Common IL.")
            (Error 412, Line 9, Col 30, Line 9, Col 32, "A type instantiation involves a byref type. This is not permitted by the rules of Common IL.")
        ]

    // NoMT SOURCE=ByrefInFSI1.fsx FSIMODE=PIPE COMPILE_ONLY=1                            # ByrefInFSI1.fsx
    [<Theory; FileInlineData("ByrefInFSI1.fsx")>]
    let``ByrefInFSI1_fsx`` compilation =
        compilation
        |> getCompilation
        |> asExe
        |> withOptions ["--warnaserror+"; "--nowarn:988"]
        |> compileExeAndRun
        |> shouldSucceed

    // SOURCE=E_ByrefUsedInInnerLambda01.fs SCFLAGS="--test:ErrorRanges"                  # E_ByrefUsedInInnerLambda01.fs
    [<Theory; FileInlineData("E_ByrefUsedInInnerLambda01.fs")>]
    let``E_ByrefUsedInInnerLambda01_fs`` compilation =
        compilation
        |> getCompilation
        |> asExe
        |> compile
        |> shouldFail
        |> withDiagnostics [
            (Error 406, Line 12, Col 34, Line 12, Col 48, "The byref-typed variable 'byrefValue' is used in an invalid way. Byrefs cannot be captured by closures or passed to inner functions.")
        ]

    // SOURCE=E_ByrefUsedInInnerLambda02.fs SCFLAGS="--test:ErrorRanges"                  # E_ByrefUsedInInnerLambda02.fs
    [<Theory; FileInlineData("E_ByrefUsedInInnerLambda02.fs")>]
    let``E_ByrefUsedInInnerLambda02_fs`` compilation =
        compilation
        |> getCompilation
        |> asExe
        |> compile
        |> shouldFail
        |> withDiagnostics [
            (Error 406, Line 11, Col 24, Line 11, Col 55, "The byref-typed variable 'byrefValue' is used in an invalid way. Byrefs cannot be captured by closures or passed to inner functions.")
        ]

    // SOURCE=E_ByrefUsedInInnerLambda03.fs SCFLAGS="--test:ErrorRanges"                  # E_ByrefUsedInInnerLambda03.fs
    [<Theory; FileInlineData("E_ByrefUsedInInnerLambda03.fs")>]
    let``E_ByrefUsedInInnerLambda03_fs`` compilation =
        compilation
        |> getCompilation
        |> asExe
        |> compile
        |> shouldFail
        |> withDiagnostics [
            (Error 406, Line 11, Col 24, Line 11, Col 60, "The byref-typed variable 'byrefValue' is used in an invalid way. Byrefs cannot be captured by closures or passed to inner functions.")
        ]

    // SOURCE=E_SetFieldToByref01.fs        SCFLAGS="--test:ErrorRanges"                  # E_SetFieldToByref01.fs
    [<Theory; FileInlineData("E_SetFieldToByref01.fs")>]
    let``E_SetFieldToByref01_fs`` compilation =
        compilation
        |> getCompilation
        |> asExe
        |> compile
        |> shouldFail
        |> withDiagnostics [
            (Error 412, Line 11, Col 17, Line 11, Col 27, "A type instantiation involves a byref type. This is not permitted by the rules of Common IL.")
            (Error 437, Line 10, Col 6, Line 10, Col 9, "A type would store a byref typed value. This is not permitted by Common IL.")
            (Error 412, Line 11, Col 50, Line 11, Col 54, "A type instantiation involves a byref type. This is not permitted by the rules of Common IL.")
        ]

    // SOURCE=E_SetFieldToByref02.fs        SCFLAGS="--test:ErrorRanges"                  # E_SetFieldToByref02.fs
    [<Theory; FileInlineData("E_SetFieldToByref02.fs")>]
    let``E_SetFieldToByref02_fs`` compilation =
        compilation
        |> getCompilation
        |> asExe
        |> compile
        |> shouldFail
        |> withDiagnostics [
            (Error 431, Line 8, Col 9, Line 8, Col 17, "A byref typed value would be stored here. Top-level let-bound byref values are not permitted.")
        ]
    // SOURCE=E_SetFieldToByref03.fs        SCFLAGS="--test:ErrorRanges"                  # E_SetFieldToByref03.fs
    [<Theory; FileInlineData("E_SetFieldToByref03.fs")>]
    let``E_SetFieldToByref03_fs`` compilation =
        compilation
        |> getCompilation
        |> asExe
        |> compile
        |> shouldFail
        |> withDiagnostics [
            (Warning 1178, Line 8, Col 6, Line 8, Col 21, "The struct, record or union type 'RecordWithByref' is not structurally comparable because the type 'byref<int>' does not satisfy the 'comparison' constraint. Consider adding the 'NoComparison' attribute to the type 'RecordWithByref' to clarify that the type is not comparable")
            (Error 412, Line 8, Col 25, Line 8, Col 26, "A type instantiation involves a byref type. This is not permitted by the rules of Common IL.")
            (Error 437, Line 8, Col 6, Line 8, Col 21, "A type would store a byref typed value. This is not permitted by Common IL.")
        ]

    // SOURCE=E_SetFieldToByref04.fs        SCFLAGS="--test:ErrorRanges"                  # E_SetFieldToByref04.fs
    [<Theory; FileInlineData("E_SetFieldToByref04.fs")>]
    let``E_SetFieldToByref04_fs`` compilation =
        compilation
        |> getCompilation
        |> asExe
        |> compile
        |> shouldFail
        |> withDiagnostics [
            (Error 412, Line 14, Col 28, Line 14, Col 37, "A type instantiation involves a byref type. This is not permitted by the rules of Common IL.")
            (Error 421, Line 14, Col 29, Line 14, Col 30, "The address of the variable 'x' cannot be used at this point")
            (Error 412, Line 19, Col 20, Line 19, Col 53, "A type instantiation involves a byref type. This is not permitted by the rules of Common IL.")
        ]

    // SOURCE=E_SetFieldToByref05.fs        SCFLAGS="--test:ErrorRanges"                  # E_SetFieldToByref05.fs
    [<Theory; FileInlineData("E_SetFieldToByref05.fs")>]
    let``E_SetFieldToByref05_fs`` compilation =
        compilation
        |> getCompilation
        |> asExe
        |> compile
        |> shouldFail
        |> withDiagnostics [
            (Warning 1178, Line 8, Col 6, Line 8, Col 17, "The struct, record or union type 'DUWithByref' is not structurally comparable because the type 'byref<int>' does not satisfy the 'comparison' constraint. Consider adding the 'NoComparison' attribute to the type 'DUWithByref' to clarify that the type is not comparable")
            (Error 412, Line 9, Col 18, Line 9, Col 28, "A type instantiation involves a byref type. This is not permitted by the rules of Common IL.")
            (Error 437, Line 8, Col 6, Line 8, Col 17, "A type would store a byref typed value. This is not permitted by Common IL.")
            (Error 412, Line 9, Col 7, Line 9, Col 8, "A type instantiation involves a byref type. This is not permitted by the rules of Common IL.")
        ]

    // SOURCE=E_FirstClassFuncTakesByref.fs SCFLAGS="--test:ErrorRanges --flaterrors"     # E_FirstClassFuncTakesByref.fs
    [<Theory; FileInlineData("E_FirstClassFuncTakesByref.fs")>]
    let``E_FirstClassFuncTakesByref_fs`` compilation =
        compilation
        |> getCompilation
        |> asExe
        |> compile
        |> shouldFail
        |> withDiagnostics [
            (Error 1, Line 8, Col 12, Line 8, Col 16, "This expression was expected to have type\n    'byref<'a>'    \nbut here has type\n    'int ref'    ")
        ]

    // SOURCE=E_StaticallyResolvedByRef01.fs SCFLAGS="--test:ErrorRanges"                 # E_StaticallyResolvedByRef01.fs
    [<Theory; FileInlineData("E_StaticallyResolvedByRef01.fs")>]
    let``E_StaticallyResolvedByRef01_fs`` compilation =
        compilation
        |> getCompilation
        |> asExe
        |> compile
        |> shouldFail
        |> withDiagnostics [
#if NETCOREAPP
            (Error 43, Line 11, Col 11, Line 11, Col 12, "The member or object constructor 'TryParse' does not take 1 argument(s). An overload was found taking 4 arguments.")
#else
            (Error 43, Line 11, Col 11, Line 11, Col 12, "The member or object constructor 'TryParse' does not take 1 argument(s). An overload was found taking 2 arguments.")
#endif
        ]

    // SOURCE=UseByrefInLambda01.fs                                                       # UseByrefInLambda01.fs
    [<Theory; FileInlineData("UseByrefInLambda01.fs")>]
    let``UseByrefInLambda01_fs`` compilation =
        compilation
        |> getCompilation
        |> asExe
        |> withOptions ["--warnaserror+"; "--nowarn:988"]
        |> compileExeAndRun
        |> shouldSucceed

#if NET7_0_OR_GREATER
// This constructor added in .NET 7: https://learn.microsoft.com/en-us/dotnet/api/system.span-1.-ctor?view=net-7.0#system-span-1-ctor(-0@)
    [<Theory; FileInlineData("ReturnFieldSetBySpan.fs")>]
    let``ReturnFieldSetBySpan_fs`` compilation =
        compilation
        |> getCompilation
        |> asExe
        |> withOptions ["--warnaserror+"; "--nowarn:988"]
        |> withLangVersionPreview
        |> compileExeAndRun
        |> shouldSucceed
        
    [<Theory; FileInlineData("ReturnSpan01.fs")>]
    let``ReturnSpan01_fs`` compilation =
        compilation
        |> getCompilation
        |> asExe
        |> withOptions ["--warnaserror+"; "--nowarn:988"]
        |> withLangVersionPreview
        |> compileExeAndRun
        |> shouldSucceed

    let spanOverLocalEscapeCases: obj[] seq =
        let case langVersion (source: string) (ranges: (int * int * int * int) list) = [| box langVersion; box source; box ranges |]
        [
            case "preview" """
module M
open System
let direct () : Span<int> =
    let mutable x = 1
    Span<int>(&x)
"""             [ 6, 5, 6, 18 ]
            case "preview" """
module M
open System
let view (r: byref<int>) : Span<int> = Span<int>(&r)
let viaCall () : Span<int> =
    let mutable x = 1
    view &x
let viaParam (r: byref<int>) : Span<int> = view &r
"""             [ 7, 5, 7, 12 ]
            case "preview" """
module M
open System
let store (dst: byref<Span<int>>) =
    let mutable x = 1
    dst <- Span<int>(&x)
"""             [ 6, 5, 6, 25 ]
            case "preview" """
module M
open System
let readOnly () : ReadOnlySpan<int> =
    let mutable x = 1
    ReadOnlySpan<int>(&x)
let bound () : Span<int> =
    let mutable x = 1
    let s = Span<int>(&x)
    s
let sliced () : Span<int> =
    let mutable x = 1
    let s = Span<int>(&x)
    s.Slice(0)
"""             [ 6, 5, 6, 26; 10, 5, 10, 6; 14, 5, 14, 15 ]
            case "preview" """
module M
open System
open System.Runtime.CompilerServices
[<Struct; IsByRefLike>]
type Holder =
    val mutable S: Span<int>
let fill (h: byref<Holder>) =
    let mutable x = 1
    h.S <- Span<int>(&x)
let reassign () =
    let mutable s = Span<int>()
    let mutable x = 1
    s <- Span<int>(&x)
    s.Length
let deref () : Span<int> =
    let mutable x = 1
    let mutable s = Span<int>(&x)
    let r = &s
    r
let reassignEscapes () : Span<int> =
    let mutable s = Span<int>()
    let mutable x = 1
    s <- Span<int>(&x)
    s
"""             [ 10, 5, 10, 25; 20, 5, 20, 6; 25, 5, 25, 6 ]
            case "preview" """
module M
open System
open System.Runtime.CompilerServices
[<Struct; IsByRefLike>]
type Holder =
    val mutable S: Span<int>
    val mutable N: int
    new (s) = { S = s; N = 0 }
let fieldOfValue () : Span<int> =
    let mutable x = 1
    let h = Holder(Span<int>(&x))
    h.S
let fieldOfAddress () : Span<int> =
    let mutable x = 1
    let mutable h = Holder(Span<int>(&x))
    h.S
let intFieldOfValue (arr: int[]) : Span<int> =
    let mutable x = 1
    let h = Holder(Span<int>(&x))
    Span<int>(arr, 0, h.N)
let intFieldOfAddress (arr: int[]) : Span<int> =
    let mutable x = 1
    let mutable h = Holder(Span<int>(&x))
    Span<int>(arr, 0, h.N)
let localField () =
    let mutable x = 1
    let mutable h = Holder()
    h.S <- Span<int>(&x)
    h.S.Length
"""             [ 13, 5, 13, 8; 17, 5, 17, 8 ]
            case "preview" """
module M
open System
let chained () : Span<int> =
    let mutable x = 1
    Span<int>(&x).Slice(0)
let chainedLocal () : Span<int> =
    let mutable x = 1
    let s = Span<int>(&x)
    s.Slice(0).Slice(1)
"""             [ 6, 5, 6, 27; 10, 5, 10, 24 ]
            case "preview" """
module M
open System
let copy (dst: byref<Span<int>>) (src: Span<int>) = dst <- src
let copyTupled (dst: byref<Span<int>>, src: Span<int>) = dst <- src
let leak (dst: byref<Span<int>>) =
    let mutable x = 1
    copy &dst (Span<int>(&x))
let leakTupled (dst: byref<Span<int>>) =
    let mutable x = 1
    copyTupled (&dst, Span<int>(&x))
let localDst () =
    let mutable x = 1
    let mutable s = Span<int>()
    copy &s (Span<int>(&x))
    s.Length
let localDstEscapes () : Span<int> =
    let mutable x = 1
    let mutable s = Span<int>()
    copy &s (Span<int>(&x))
    s
let heapSrc (dst: byref<Span<int>>) (arr: int[]) =
    copy &dst (Span<int>(arr))
let tryRead (input: byref<Span<int>>) (n: outref<int>) = n <- input.Length
let read (input: byref<Span<int>>) =
    let mutable n = 0
    tryRead &input &n
    n
let tryReadRef (input: byref<Span<int>>) (n: byref<int>) = n <- input.Length
let readRef (input: byref<Span<int>>) =
    let mutable n = 0
    tryReadRef &input &n
    n
let cmp (a: inref<Span<int>>) (b: Span<int>) = a.Length + b.Length
let compare (a: inref<Span<int>>) =
    let mutable x = 1
    cmp &a (Span<int>(&x))
[<Struct; System.Runtime.CompilerServices.IsByRefLike>]
type Holder =
    val mutable S: Span<int>
    member this.Set(s) = this.S <- s
let leakReceiver (h: byref<Holder>) =
    let mutable x = 1
    h.Set(Span<int>(&x))
"""             [ 8, 5, 8, 30; 11, 5, 11, 37; 21, 5, 21, 6; 32, 5, 32, 25; 44, 5, 44, 25 ]
            case "preview" """
module M
open System
let pass (s: byref<Span<int>>) : byref<Span<int>> = &s
let viaByrefResult () : Span<int> =
    let mutable x = 1
    let mutable s = Span<int>(&x)
    let r = &pass &s
    r
let view (r: byref<int>, s: byref<Span<int>>) = Span<int>(&r)
let tupled (heap: int[]) : Span<int> =
    let mutable x = 1
    let mutable hs = Span<int>(heap)
    view (&x, &hs)
"""             [ 9, 5, 9, 6; 14, 5, 14, 19 ]
            case "preview" """
module M
open System
open System.Runtime.CompilerServices
[<Struct>]
type S =
    val mutable F: int
    member this.AsSpan() : Span<int> = Span<int>(&this.F)
let structReceiver () : Span<int> =
    let mutable s = S()
    s.AsSpan()
[<Struct; IsByRefLike>]
type R = { Sp: Span<int> }
let recordDirect () : R =
    let mutable x = 1
    { Sp = Span<int>(&x) }
let recordHeap (arr: int[]) : R =
    { Sp = Span<int>(arr) }
[<Struct; IsByRefLike>]
type U = U of Span<int>
let unionBound () : U =
    let mutable x = 1
    let u = U (Span<int>(&x))
    u
let unionDirect () : U =
    let mutable x = 1
    U (Span<int>(&x))
let unionField () : Span<int> =
    let mutable x = 1
    let u = U (Span<int>(&x))
    match u with U s -> s
"""             [ 11, 5, 11, 15; 16, 5, 16, 27; 24, 5, 24, 6; 27, 5, 27, 22; 31, 25, 31, 26 ]
            case "preview" """
module M
open System
let inOut () : Span<int> =
    let mutable x = 1
    Lib.InOut(&x)
let unscopedOut () : Span<int> =
    let mutable x = 1
    Lib.UnscopedOut(&x)
let copyScoped () : Span<int> =
    let mutable x = 1
    let mutable s = Span<int>(&x)
    Lib.Copy(&s)
let scopedAddr () : Span<int> =
    let mutable x = 1
    Lib.ScopedAddr(&x)
let instOut (o: Inst) : Span<int> =
    let mutable x = 1
    o.Out(&x)
let instScoped (o: Inst) : Span<int> =
    let mutable x = 1
    o.Scoped(&x)
let instRef (o: Inst) : Span<int> =
    let mutable x = 1
    o.Ref(&x)
let csField (h: byref<CsHolder>) =
    let mutable x = 1
    h.S <- Span<int>(&x)
let csFieldLocal () =
    let mutable x = 1
    let mutable h = CsHolder()
    h.S <- Span<int>(&x)
    h.S.Length
let csFieldRead () : Span<int> =
    let mutable x = 1
    let mutable h = CsHolder()
    h.S <- Span<int>(&x)
    h.S
"""             [ 6, 5, 6, 18; 9, 5, 9, 24; 13, 5, 13, 17; 25, 5, 25, 14; 28, 5, 28, 25; 38, 5, 38, 8 ]
            case "preview" """
module M
open System
let consume (s: Span<int>) = s.Length
let local () =
    let mutable x = 1
    let s = Span<int>(&x)
    s[0] <- 2
    consume (Span<int>(&x)) + s[0]
let heap (arr: int[]) : Span<int> = Span<int>(arr)
let heapRef (arr: int[]) : Span<int> = Span<int>(&arr[0])
let first (s: byref<Span<int>>) : Span<int> = s
let heapLocal (arr: int[]) : Span<int> =
    let mutable s = Span<int>(arr)
    first &s
"""             []
            case "preview" """
module M
open System
open System.Runtime.InteropServices
let take (input: ReadOnlySpan<int>) : ReadOnlySpan<int> =
    let mutable n = 0
    Lib.Take(input, &n)
let created () : Span<int> =
    let mutable x = 1
    MemoryMarshal.CreateSpan(&x, 1)
"""             []
            case "preview" """
module M
open System
let copy (dst: byref<Span<int>>) (src: Span<int>) = dst <- src
let aliasRead () : Span<int> =
    let mutable x = 1
    let mutable s = Span<int>()
    let r = &s
    s <- Span<int>(&x)
    r
let aliasWriteLocal () =
    let mutable x = 1
    let mutable s = Span<int>()
    let r = &s
    r <- Span<int>(&x)
    s.Length
let aliasWriteEscapes () : Span<int> =
    let mutable x = 1
    let mutable s = Span<int>()
    let r = &s
    r <- Span<int>(&x)
    s
let aliasCopy () : Span<int> =
    let mutable x = 1
    let mutable s = Span<int>()
    let r = &s
    copy &r (Span<int>(&x))
    s
"""             [ 10, 5, 10, 6; 22, 5, 22, 6; 28, 5, 28, 6 ]
            case "preview" """
module M
open System
let forLoop (dst: byref<Span<int>>) =
    let mutable x = 1
    let mutable s = Span<int>()
    for i in 0 .. 1 do
        dst <- s
        s <- Span<int>(&x)
let whileLoop (dst: byref<Span<int>>) =
    let mutable x = 1
    let mutable s = Span<int>()
    let mutable i = 0
    while i < 2 do
        dst <- s
        s <- Span<int>(&x)
        i <- i + 1
let loopLocal () =
    let mutable x = 1
    let mutable s = Span<int>()
    for i in 0 .. 1 do
        let t = s
        s <- Span<int>(&x)
        t.Length |> ignore
"""             [ 8, 9, 8, 17; 15, 9, 15, 17 ]
            case "preview" """
module M
open System
let set (dst: byref<Span<int>>) (r: byref<int>) = dst <- Span<int>(&r)
let leakAddr (dst: byref<Span<int>>) =
    let mutable x = 1
    set &dst &x
let elem () : Span<int> =
    let mutable x = 1
    let s = Span<int>(&x)
    Span<int>(&s[0])
let unscopedGet () : Span<int> =
    let mutable x = 1
    let mutable h = CsHolder()
    h.S <- Span<int>(&x)
    let r = &h.Get()
    r
let csSet (h: byref<CsHolder>) =
    let mutable x = 1
    h.Set(Span<int>(&x))
let viaIface (o: IScoped) : Span<int> =
    let mutable x = 1
    let s = Span<int>(&x)
    o.Pass(&s)
let viaVirt (o: VScoped) : Span<int> =
    let mutable x = 1
    let s = Span<int>(&x)
    o.Pass(&s)
"""             [ 7, 5, 7, 16; 11, 5, 11, 21; 17, 5, 17, 6; 20, 5, 20, 25; 24, 5, 24, 15; 28, 5, 28, 15 ]
            case "preview" """
module M
open System
open System.Runtime.CompilerServices
[<Struct>]
type Plain =
    val mutable N: int
[<Struct; IsByRefLike>]
type Inner =
    val mutable S: Span<int>
    val mutable N: int
[<Struct; IsByRefLike>]
type Outer =
    val mutable I: Inner
let copy (dst: byref<Span<int>>) (src: Span<int>) = dst <- src
let plainField (arr: int[]) : Span<int> =
    let mutable p = Plain()
    Span<int>(arr, 0, p.N)
let intFieldAddr () : Span<int> =
    let mutable i = Inner()
    Span<int>(&i.N)
let nestedLocal () =
    let mutable x = 1
    let mutable o = Outer()
    o.I.S <- Span<int>(&x)
    o.I.S.Length
let nestedCopy () : Outer =
    let mutable x = 1
    let mutable o = Outer()
    copy &o.I.S (Span<int>(&x))
    o
"""             [ 21, 5, 21, 20; 31, 5, 31, 6 ]
            case "preview" """
module M
open System
let bump (h: byref<CsHolder>) =
    let mutable c = 0
    h.Bump(&c)
    c
let peek (h: byref<CsHolder>) =
    let mutable c = 0
    h.Peek(&c)
let tryRead (s: byref<Span<int>>) =
    let mutable v = 0
    if Lib.TryRead(&s, &v) then v else 0
"""             []
            case "preview" """
module M
open System
let alias () =
    let mutable x = 1
    let s = Span<int>(&x)
    let r = &s[0]
    let r2 = &r
    r2 + 1
let aliasReturned () : Span<int> =
    let mutable x = 1
    let s = Span<int>(&x)
    let r = &s[0]
    let r2 = &r
    Span<int>(&r2)
"""             [ 15, 5, 15, 19 ]
            case "preview" """
module M
open System
let pick (arr: int[]) : Span<int> =
    let mutable x = 1
    Span<int>(&Lib.Pick(Span<int>(&x), &arr[0]))
"""             []
            case "preview" """
module M
open System
type Base() =
    member _.View(r: byref<int>) : Span<int> = Span<int>(&r)
type Derived() =
    inherit Base()
    member _.Leak() : Span<int> =
        let mutable x = 1
        base.View(&x)
type CsDerived() =
    inherit CsBase()
    member _.Leak(dst: byref<Span<int>>) =
        let mutable x = 1
        base.Set(&dst, Span<int>(&x))
"""             [ 10, 9, 10, 22; 15, 9, 15, 38 ]
            case "preview" """
module M
open System
let pass (s: byref<Span<int>>) : byref<Span<int>> = &s
let mutateAfterAlias () : Span<int> =
    let mutable x = 1
    let mutable s = Span<int>()
    let r = &pass &s
    s <- Span<int>(&x)
    r
"""             [ 10, 5, 10, 6 ]
            case "preview" """
module M
open System
let heapOut (n: outref<int>) (arr: 'T[]) : Span<'T> =
    n <- 0
    Span<'T>(arr)
let useGeneric (arr: int[]) : Span<int> =
    let mutable n = 0
    heapOut &n arr
type G<'T>() =
    member _.HeapOut(n: outref<int>, arr: 'T[]) : Span<'T> =
        n <- 0
        Span<'T>(arr)
let useGenericMember (g: G<int>) (arr: int[]) : Span<int> =
    let mutable n = 0
    g.HeapOut(&n, arr)
"""             []
            case "preview" """
module M
open System
open System.Runtime.InteropServices
let branchLocalOnly (flag: bool) =
    let mutable s = Span<int>()
    let mutable t = Span<int>()
    let r: byref<Span<int>> = if flag then &s else &t
    let mutable x = 1
    r <- Span<int>(&x)
    s.Length + t.Length
let matchLocalOnly (o: int option) =
    let mutable s = Span<int>()
    let mutable t = Span<int>()
    let r: byref<Span<int>> = match o with Some v when v > 0 -> &s | _ -> &t
    let mutable x = 1
    r <- Span<int>(&x)
    s.Length + t.Length
let branchEscapes (flag: bool) : Span<int> =
    let mutable s = Span<int>()
    let mutable t = Span<int>()
    let r: byref<Span<int>> = if flag then &s else &t
    let mutable x = 1
    s <- Span<int>(&x)
    r
type C =
    static member TryGet(arr: int[], [<Out>] n: byref<int>) : Span<int> =
        n <- 1
        Span<int>(arr)
let outAttribute (arr: int[]) : Span<int> =
    let mutable n = 0
    C.TryGet(arr, &n)
"""             [ 25, 5, 25, 6 ]
            case "preview" (
                """
module M
open System
let pick (a: byref<Span<int>>) (b: byref<Span<int>>) : byref<Span<int>> = &a
let chain () =
    let mutable s = Span<int>()
    let r0 = &s
"""
                + String.concat "" [ for i in 1 .. 40 -> $"    let r{i} = &pick &r{i - 1} &r{i - 1}\n" ]
                + "    r40.Length\n")
                []
            case "11.0" """module M
open System
let direct () : Span<int> =
    let mutable x = 1
    Span<int>(&x)
"""             []
        ]

    [<Theory; MemberData(nameof spanOverLocalEscapeCases)>]
    let ``SpanOverLocalEscape`` (langVersion: string) (source: string) (ranges: (int * int * int * int) list) =
        let csLib =
            CSharp """
using System;
using System.Diagnostics.CodeAnalysis;
using System.Runtime.InteropServices;
public static class Lib {
    public static ReadOnlySpan<int> Take(ReadOnlySpan<int> input, out int n) { n = input.Length; return input; }
    public static Span<int> InOut([In, Out] ref int x) => new Span<int>(ref x);
    public static Span<int> UnscopedOut([UnscopedRef] out int x) { x = 0; return new Span<int>(ref x); }
    public static Span<int> Copy(scoped ref Span<int> s) => s;
    public static Span<int> ScopedAddr(scoped ref int x) => default;
    public static bool TryRead(ref Span<int> s, ref int result) { result = s.Length; return true; }
    public static ref int Pick(scoped Span<int> ignored, ref int value) => ref value;
}
public class CsBase { public void Set(ref Span<int> dst, Span<int> src) { dst = src; } }
public class Inst {
    public Span<int> Out(out int x) { x = 0; return default; }
    public Span<int> Scoped(scoped ref int x) => default;
    public Span<int> Ref(ref int x) => new Span<int>(ref x);
}
public ref struct CsHolder {
    public Span<int> S;
    public void Set(Span<int> s) { S = s; }
    public void Bump(ref int c) { c++; }
    public void Peek(in int v) { }
    [UnscopedRef] public ref Span<int> Get() => ref S;
}
public interface IScoped { Span<int> Pass(scoped in Span<int> s); }
public abstract class VScoped { public abstract Span<int> Pass(scoped in Span<int> s); }
"""
            |> withName "SpanOverLocalEscapeLib"
            |> withCSharpLanguageVersionPreview

        FSharp source
        |> asLibrary
        |> withLangVersion langVersion
        |> withReferences [ csLib ]
        |> compile
        |> withDiagnostics [
            for l1, c1, l2, c2 in ranges ->
                (Warning 3926, Line l1, Col c1, Line l2, Col c2, "This Span or IsByRefLike value may refer to the address of a local value and is used where it can escape the scope of that value. The memory it refers to is not valid after the function returns. Use the value only within this function, or create it over heap memory such as an array.")
        ]
    [<Fact>]
    let ``SpanOverLocalEscape loop check keeps unused value warnings`` () =
        FSharp """
module M
let f () =
    for i in 0 .. 1 do
        let unused = i
        ()
"""
        |> asLibrary
        |> withLangVersionPreview
        |> withOptions [ "--warnon:1182" ]
        |> typecheck
        |> withDiagnostics [ (Warning 1182, Line 5, Col 13, Line 5, Col 19, "The value 'unused' is unused") ]
#endif

#if NETCOREAPP
    [<Theory; FileInlineData("E_TopLevelByref.fs")>]
    let``E_TopLevelByref_fs`` compilation =
        compilation
        |> getCompilation
        |> asExe
        |> compile
        |> shouldFail
        |> withDiagnostics [
            (Error 431, Line 6, Col 5, Line 6, Col 13, "A byref typed value would be stored here. Top-level let-bound byref values are not permitted.")
        ]
        
    [<Theory; FileInlineData("E_SpanUsedInInnerLambda01.fs")>]
    let``E_SpanUsedInInnerLambda01_fs`` compilation =
        compilation
        |> getCompilation
        |> asExe
        |> compile
        |> shouldFail
        |> withDiagnostics [
            (Error 406, Line 8, Col 34, Line 8, Col 45, "The byref-typed variable 'span' is used in an invalid way. Byrefs cannot be captured by closures or passed to inner functions.")
        ]
        
    [<Theory; FileInlineData("E_SpanUsedInInnerLambda02.fs")>]
    let``E_SpanUsedInInnerLambda02_fs`` compilation =
        compilation
        |> getCompilation
        |> asExe
        |> compile
        |> shouldFail
        |> withDiagnostics [
            (Error 406, Line 8, Col 34, Line 8, Col 45, "The byref-typed variable 'span' is used in an invalid way. Byrefs cannot be captured by closures or passed to inner functions.")
        ]
#endif
