// Copyright (c) Microsoft Corporation. All Rights Reserved. See License.txt in the project root for license information.
// Generated from the current FCS assembly and eng/analyzers/Policy.json. Do not edit; regenerate with TEST_UPDATE_BSL=1.
module internal FSharp.Compiler.AnalyzerGeneratedProjection

open FSharp.Analyzers
open FSharp.Compiler.AnalyzerTree
open FSharp.Compiler.AnalyzerProjection
open FSharp.Compiler.Text

let private syntaxKinds =
    let r0 = [| 19; 32; 33; 34; 35; 36; 37; 38; 39; 40; 41; 42; 43; 44; 45; 46; 47; 48; 49; 50; 51; 52; 53; 54; 55; 56; 57; 58; 59; 60; 61; 62; 64; 66; 67; 68; 69; 70; 71; 72; 73; 74; 75; 76; 77; 78; 79; 80; 81; 82; 83; 84; 85; 86; 87; 88; 89; 90; 91; 92; 93; 94; 95; 96; 97; 98; 99; 100; 101; 102; 103; 104; 105; 106; 107; 108; 109; 110; 111; 112; 113; 114; 115; 116; 117; 118; 119; 120; 121; 122; 123; 124; 125; 126; 127; 128; 129; 130; 131; 132; 134; 135; 136; 137; 138; 139; 140; 141; 142; 143; 144; 145; 146; 147; 148; 149; 150; 151; 152; 153; 154; 155; 156; 157; 158; 159; 160; 161; 162; 163; 164; 165; 166; 167; 168; 169; 170; 171; 172; 173; 174; 175; 176; 177; 178; 199; 200; 201; 202; 203; 204; 205; 206; 207; 208; 209; 210; 211; 212; 213; 214; 215; 216; 217; 218; 219; 220; 221; 222; 223; 224; 225; 226; 227; 230; 231; 232; 233; 234; 235; 236; 237; 238; 239; 240; 241; 242; 243; 244; 245; 246; 247; 248; 249; 250; 251; 252; 253; 254; 255; 256; 257; 258; 259; 260; 261; 262; 263; 264; 265; 266; 267; 268; 269; 270; 271; 272; 273; 274; 275; 276; 277; 278; 279; 280; 281; 282; 283; 284; 285; 286; 287; 288; 289; 290; 291; 292; 293; 294; 295; 296; 297; 298; 299; 300; 301; 302; 303; 304; 305; 306; 307; 308; 309; 310; 311; 312 |]
    let r1 = [| 20; 21; 22; 23; 24; 25 |]
    let r2 = [| 21; 22; 23; 24; 25 |]
    let r3 = [| 19; 20; 21; 22; 23; 24; 25; 26; 32; 33; 34; 35; 36; 37; 38; 39; 40; 41; 42; 43; 44; 45; 46; 47; 48; 49; 50; 51; 52; 53; 54; 55; 56; 57; 58; 59; 60; 61; 62; 63; 64; 66; 67; 68; 69; 70; 71; 72; 73; 74; 75; 76; 77; 78; 79; 80; 81; 82; 83; 84; 85; 86; 87; 88; 89; 90; 91; 92; 93; 94; 95; 96; 97; 98; 99; 100; 101; 102; 103; 104; 105; 106; 107; 108; 109; 110; 111; 112; 113; 114; 115; 116; 117; 118; 119; 120; 121; 122; 123; 124; 125; 126; 127; 128; 129; 130; 131; 132; 134; 135; 136; 137; 138; 139; 140; 141; 142; 143; 144; 145; 146; 147; 148; 149; 150; 151; 152; 153; 154; 155; 156; 157; 158; 159; 160; 161; 162; 163; 164; 165; 166; 167; 168; 169; 170; 171; 172; 173; 174; 175; 176; 177; 178; 179; 180; 181; 182; 183; 184; 185; 186; 187; 188; 189; 199; 200; 201; 202; 203; 204; 205; 206; 207; 208; 209; 210; 211; 212; 213; 214; 215; 216; 217; 218; 219; 220; 221; 222; 223; 224; 225; 226; 227; 230; 231; 232; 233; 234; 235; 236; 237; 238; 239; 240; 241; 242; 243; 244; 245; 246; 247; 248; 249; 250; 251; 252; 253; 254; 255; 256; 257; 258; 259; 260; 261; 262; 263; 264; 265; 266; 267; 268; 269; 270; 271; 272; 273; 274; 275; 276; 277; 278; 279; 280; 281; 282; 283; 284; 285; 286; 287; 288; 289; 290; 291; 292; 293; 294; 295; 296; 297; 298; 299; 300; 301; 302; 303; 304; 305; 306; 307; 308; 309; 310; 311; 312 |]
    let r4 = [| 19; 20; 21; 22; 23; 24; 25; 26; 27; 28; 29; 32; 33; 34; 35; 36; 37; 38; 39; 40; 41; 42; 43; 44; 45; 46; 47; 48; 49; 50; 51; 52; 53; 54; 55; 56; 57; 58; 59; 60; 61; 62; 63; 64; 65; 66; 67; 68; 69; 70; 71; 72; 73; 74; 75; 76; 77; 78; 79; 80; 81; 82; 83; 84; 85; 86; 87; 88; 89; 90; 91; 92; 93; 94; 95; 96; 97; 98; 99; 100; 101; 102; 103; 104; 105; 106; 107; 108; 109; 110; 111; 112; 113; 114; 115; 116; 117; 118; 119; 120; 121; 122; 123; 124; 125; 126; 127; 128; 129; 130; 131; 132; 134; 135; 136; 137; 138; 139; 140; 141; 142; 143; 144; 145; 146; 147; 148; 149; 150; 151; 152; 153; 154; 155; 156; 157; 158; 159; 160; 161; 162; 163; 164; 165; 166; 167; 168; 169; 170; 171; 172; 173; 174; 175; 176; 177; 178; 179; 180; 181; 182; 183; 184; 185; 186; 187; 188; 189; 190; 191; 192; 193; 194; 195; 196; 197; 198; 199; 200; 201; 202; 203; 204; 205; 206; 207; 208; 209; 210; 211; 212; 213; 214; 215; 216; 217; 218; 219; 220; 221; 222; 223; 224; 225; 226; 227; 230; 231; 232; 233; 234; 235; 236; 237; 238; 239; 240; 241; 242; 243; 244; 245; 246; 247; 248; 249; 250; 251; 252; 253; 254; 255; 256; 257; 258; 259; 260; 261; 262; 263; 264; 265; 266; 267; 268; 269; 270; 271; 272; 273; 274; 275; 276; 277; 278; 279; 280; 281; 282; 283; 284; 285; 286; 287; 288; 289; 290; 291; 292; 293; 294; 295; 296; 297; 298; 299; 300; 301; 302; 303; 304; 305; 306; 307; 308; 309; 310; 311; 312 |]
    let r5 = [| 19; 20; 21; 22; 23; 24; 25; 29; 32; 33; 34; 35; 36; 37; 38; 39; 40; 41; 42; 43; 44; 45; 46; 47; 48; 49; 50; 51; 52; 53; 54; 55; 56; 57; 58; 59; 60; 61; 62; 64; 65; 66; 67; 68; 69; 70; 71; 72; 73; 74; 75; 76; 77; 78; 79; 80; 81; 82; 83; 84; 85; 86; 87; 88; 89; 90; 91; 92; 93; 94; 95; 96; 97; 98; 99; 100; 101; 102; 103; 104; 105; 106; 107; 108; 109; 110; 111; 112; 113; 114; 115; 116; 117; 118; 119; 120; 121; 122; 123; 124; 125; 126; 127; 128; 129; 130; 131; 132; 134; 135; 136; 137; 138; 139; 140; 141; 142; 143; 144; 145; 146; 147; 148; 149; 150; 151; 152; 153; 154; 155; 156; 157; 158; 159; 160; 161; 162; 163; 164; 165; 166; 167; 168; 169; 170; 171; 172; 173; 174; 175; 176; 177; 178; 190; 191; 192; 193; 194; 195; 196; 197; 198; 199; 200; 201; 202; 203; 204; 205; 206; 207; 208; 209; 210; 211; 212; 213; 214; 215; 216; 217; 218; 219; 220; 221; 222; 223; 224; 225; 226; 227; 230; 231; 232; 233; 234; 235; 236; 237; 238; 239; 240; 241; 242; 243; 244; 245; 246; 247; 248; 249; 250; 251; 252; 253; 254; 255; 256; 257; 258; 259; 260; 261; 262; 263; 264; 265; 266; 267; 268; 269; 270; 271; 272; 273; 274; 275; 276; 277; 278; 279; 280; 281; 282; 283; 284; 285; 286; 287; 288; 289; 290; 291; 292; 293; 294; 295; 296; 297; 298; 299; 300; 301; 302; 303; 304; 305; 306; 307; 308; 309; 310; 311; 312 |]
    let r6 = [| 40; 41; 42; 43; 44; 45; 46; 47; 48; 49; 50; 51; 52; 53; 54; 55; 56; 57; 58; 59; 60; 61; 152; 153; 154; 155; 156; 157; 158; 159; 160; 221; 222; 223; 224; 236 |]
    let r7 = [| 19; 32; 33; 34; 35; 36; 37; 38; 39; 40; 41; 42; 43; 44; 45; 46; 47; 48; 49; 50; 51; 52; 53; 54; 55; 56; 57; 58; 59; 60; 61; 62; 63; 64; 66; 67; 68; 69; 70; 71; 72; 73; 74; 75; 76; 77; 78; 79; 80; 81; 82; 83; 84; 85; 86; 87; 88; 89; 90; 91; 92; 93; 94; 95; 96; 97; 98; 99; 100; 101; 102; 103; 104; 105; 106; 107; 108; 109; 110; 111; 112; 113; 114; 115; 116; 117; 118; 119; 120; 121; 122; 123; 124; 125; 126; 127; 128; 129; 130; 131; 132; 134; 135; 136; 137; 138; 139; 140; 141; 142; 143; 144; 145; 146; 147; 148; 149; 150; 151; 152; 153; 154; 155; 156; 157; 158; 159; 160; 161; 162; 163; 164; 165; 166; 167; 168; 169; 170; 171; 172; 173; 174; 175; 176; 177; 178; 199; 200; 201; 202; 203; 204; 205; 206; 207; 208; 209; 210; 211; 212; 213; 214; 215; 216; 217; 218; 219; 220; 221; 222; 223; 224; 225; 226; 227; 230; 231; 232; 233; 234; 235; 236; 237; 238; 239; 240; 241; 242; 243; 244; 245; 246; 247; 248; 249; 250; 251; 252; 253; 254; 255; 256; 257; 258; 259; 260; 261; 262; 263; 264; 265; 266; 267; 268; 269; 270; 271; 272; 273; 274; 275; 276; 277; 278; 279; 280; 281; 282; 283; 284; 285; 286; 287; 288; 289; 290; 291; 292; 293; 294; 295; 296; 297; 298; 299; 300; 301; 302; 303; 304; 305; 306; 307; 308; 309; 310; 311; 312 |]
    let r8 = [| 19; 32; 33; 34; 35; 36; 37; 38; 39; 40; 41; 42; 43; 44; 45; 46; 47; 48; 49; 50; 51; 52; 53; 54; 55; 56; 57; 58; 59; 60; 61; 62; 64; 65; 66; 67; 68; 69; 70; 71; 72; 73; 74; 75; 76; 77; 78; 79; 80; 81; 82; 83; 84; 85; 86; 87; 88; 89; 90; 91; 92; 93; 94; 95; 96; 97; 98; 99; 100; 101; 102; 103; 104; 105; 106; 107; 108; 109; 110; 111; 112; 113; 114; 115; 116; 117; 118; 119; 120; 121; 122; 123; 124; 125; 126; 127; 128; 129; 130; 131; 132; 134; 135; 136; 137; 138; 139; 140; 141; 142; 143; 144; 145; 146; 147; 148; 149; 150; 151; 152; 153; 154; 155; 156; 157; 158; 159; 160; 161; 162; 163; 164; 165; 166; 167; 168; 169; 170; 171; 172; 173; 174; 175; 176; 177; 178; 199; 200; 201; 202; 203; 204; 205; 206; 207; 208; 209; 210; 211; 212; 213; 214; 215; 216; 217; 218; 219; 220; 221; 222; 223; 224; 225; 226; 227; 230; 231; 232; 233; 234; 235; 236; 237; 238; 239; 240; 241; 242; 243; 244; 245; 246; 247; 248; 249; 250; 251; 252; 253; 254; 255; 256; 257; 258; 259; 260; 261; 262; 263; 264; 265; 266; 267; 268; 269; 270; 271; 272; 273; 274; 275; 276; 277; 278; 279; 280; 281; 282; 283; 284; 285; 286; 287; 288; 289; 290; 291; 292; 293; 294; 295; 296; 297; 298; 299; 300; 301; 302; 303; 304; 305; 306; 307; 308; 309; 310; 311; 312 |]
    let r9 = [| 152; 153; 154; 155; 156; 157; 158; 159; 160; 221; 222; 223; 224; 236 |]
    let r10 = [| 173 |]
    let r11 = [| 19; 20; 21; 22; 23; 24; 25; 32; 33; 34; 35; 36; 37; 38; 39; 40; 41; 42; 43; 44; 45; 46; 47; 48; 49; 50; 51; 52; 53; 54; 55; 56; 57; 58; 59; 60; 61; 62; 63; 64; 66; 67; 68; 69; 70; 71; 72; 73; 74; 75; 76; 77; 78; 79; 80; 81; 82; 83; 84; 85; 86; 87; 88; 89; 90; 91; 92; 93; 94; 95; 96; 97; 98; 99; 100; 101; 102; 103; 104; 105; 106; 107; 108; 109; 110; 111; 112; 113; 114; 115; 116; 117; 118; 119; 120; 121; 122; 123; 124; 125; 126; 127; 128; 129; 130; 131; 132; 134; 135; 136; 137; 138; 139; 140; 141; 142; 143; 144; 145; 146; 147; 148; 149; 150; 151; 152; 153; 154; 155; 156; 157; 158; 159; 160; 161; 162; 163; 164; 165; 166; 167; 168; 169; 170; 171; 172; 173; 174; 175; 176; 177; 178; 179; 180; 181; 182; 183; 184; 185; 186; 187; 188; 189; 199; 200; 201; 202; 203; 204; 205; 206; 207; 208; 209; 210; 211; 212; 213; 214; 215; 216; 217; 218; 219; 220; 221; 222; 223; 224; 225; 226; 227; 230; 231; 232; 233; 234; 235; 236; 237; 238; 239; 240; 241; 242; 243; 244; 245; 246; 247; 248; 249; 250; 251; 252; 253; 254; 255; 256; 257; 258; 259; 260; 261; 262; 263; 264; 265; 266; 267; 268; 269; 270; 271; 272; 273; 274; 275; 276; 277; 278; 279; 280; 281; 282; 283; 284; 285; 286; 287; 288; 289; 290; 291; 292; 293; 294; 295; 296; 297; 298; 299; 300; 301; 302; 303; 304; 305; 306; 307; 308; 309; 310; 311; 312 |]
    let r12 = [| 19; 20; 21; 22; 23; 24; 25; 32; 33; 34; 35; 36; 37; 38; 39; 40; 41; 42; 43; 44; 45; 46; 47; 48; 49; 50; 51; 52; 53; 54; 55; 56; 57; 58; 59; 60; 61; 62; 64; 65; 66; 67; 68; 69; 70; 71; 72; 73; 74; 75; 76; 77; 78; 79; 80; 81; 82; 83; 84; 85; 86; 87; 88; 89; 90; 91; 92; 93; 94; 95; 96; 97; 98; 99; 100; 101; 102; 103; 104; 105; 106; 107; 108; 109; 110; 111; 112; 113; 114; 115; 116; 117; 118; 119; 120; 121; 122; 123; 124; 125; 126; 127; 128; 129; 130; 131; 132; 134; 135; 136; 137; 138; 139; 140; 141; 142; 143; 144; 145; 146; 147; 148; 149; 150; 151; 152; 153; 154; 155; 156; 157; 158; 159; 160; 161; 162; 163; 164; 165; 166; 167; 168; 169; 170; 171; 172; 173; 174; 175; 176; 177; 178; 190; 191; 192; 193; 194; 195; 196; 197; 198; 199; 200; 201; 202; 203; 204; 205; 206; 207; 208; 209; 210; 211; 212; 213; 214; 215; 216; 217; 218; 219; 220; 221; 222; 223; 224; 225; 226; 227; 230; 231; 232; 233; 234; 235; 236; 237; 238; 239; 240; 241; 242; 243; 244; 245; 246; 247; 248; 249; 250; 251; 252; 253; 254; 255; 256; 257; 258; 259; 260; 261; 262; 263; 264; 265; 266; 267; 268; 269; 270; 271; 272; 273; 274; 275; 276; 277; 278; 279; 280; 281; 282; 283; 284; 285; 286; 287; 288; 289; 290; 291; 292; 293; 294; 295; 296; 297; 298; 299; 300; 301; 302; 303; 304; 305; 306; 307; 308; 309; 310; 311; 312 |]
    let r13 = [| 221; 222; 223; 224 |]
    let r14 = [| 236 |]
    let r15 = [| 310; 311 |]
    let r16 = [|  |]
    [|
        r0; r1; r2; r3; r4; r5; r0; r0; r0; r0; r0; r0; r0; r6; r0; r7
        r0; r8; r0; r0; r0; r0; r0; r0; r0; r0; r0; r0; r0; r0; r0; r9
        r0; r10; r0; r11; r11; r12; r12; r0; r0; r13; r0; r0; r0; r0; r14; r0
        r0; r0; r0; r0; r0; r0; r0; r0; r0; r0; r0; r0; r0; r0; r0; r15
        r0; r16; r16; r16; r16; r16; r16; r16; r16; r16
    |]
let private typedKinds =
    let r0 = [|  |]
    let r1 = [| 5; 6; 7; 8; 9; 10; 11; 12; 13; 14; 15; 16; 17; 18; 19; 20; 21; 22; 23; 24; 25; 26; 27; 28; 29; 30; 31; 33; 34; 35; 36; 37; 38; 39; 40; 41; 42; 43; 44; 45; 46; 47; 48; 49; 50; 51 |]
    let r2 = [| 1; 2; 3; 4; 5; 6; 7; 8; 9; 10; 11; 12; 13; 14; 15; 16; 17; 18; 19; 20; 21; 22; 23; 24; 25; 26; 27; 28; 29; 30; 31; 33; 34; 35; 36; 37; 38; 39; 40; 41; 42; 43; 44; 45; 46; 47; 48; 49; 50; 51 |]
    let r3 = [| 2; 3; 4; 5; 6; 7; 8; 9; 10; 11; 12; 13; 14; 15; 16; 17; 18; 19; 20; 21; 22; 23; 24; 25; 26; 27; 28; 29; 30; 31; 33; 34; 35; 36; 37; 38; 39; 40; 41; 42; 43; 44; 45; 46; 47; 48; 49; 50; 51 |]
    let r4 = [| 53 |]
    let r5 = [| 54 |]
    let r6 = [| 1; 2; 3; 4; 5; 6; 7; 8; 9; 10; 11; 12; 13; 14; 15; 16; 17; 18; 19; 20; 21; 22; 23; 24; 25; 26; 27; 28; 29; 30; 31; 33; 34; 35; 36; 37; 38; 39; 40; 41; 42; 43; 44; 45; 46; 47; 48; 49; 50; 51; 52; 53; 55 |]
    let r7 = [| 56 |]
    let r8 = [| 56; 57 |]
    [|
        r0; r0; r0; r0; r0; r0; r0; r0; r0; r0; r0; r0; r0; r0; r0; r0
        r0; r0; r0; r0; r0; r0; r0; r0; r0; r0; r0; r0; r0; r0; r0; r0
        r0; r0; r0; r0; r0; r0; r0; r0; r0; r0; r0; r0; r0; r0; r0; r0
        r0; r0; r0; r0; r0; r0; r0; r0; r0; r0; r0; r0; r0; r0; r0; r0
        r0; r1; r2; r3; r1; r4; r5; r6; r7; r8
    |]
let private syntaxBranches = [| false; false; false; false; false; false; false; false; false; false; false; false; false; false; false; false; false; false; false; true; true; false; false; false; false; false; true; true; true; true; false; false; true; true; true; true; true; true; true; true; false; false; false; false; false; false; false; false; false; false; false; false; false; false; false; false; false; false; false; false; true; false; true; true; true; true; true; true; true; true; true; true; true; true; true; true; true; true; true; true; true; true; true; true; true; true; true; true; true; true; true; true; true; true; true; true; false; false; true; true; true; true; true; true; true; true; true; true; true; true; true; true; false; true; true; true; false; true; true; true; true; true; true; true; true; true; true; true; false; true; true; true; true; false; true; true; true; true; true; true; true; true; true; true; true; true; false; true; true; false; true; true; false; true; true; true; true; false; false; true; true; true; true; true; true; true; true; true; true; true; true; true; true; false; true; true; true; true; true; false; true; true; true; true; true; true; true; true; true; true; true; false; true; true; true; true; true; true; true; false; true; true; false; false; true; true; true; true; true; true; true; true; true; true; true; false; false; true; true; false; true; false; false; true; true; false; true; true; false; false; true; true; true; true; false; false; false; true; true; true; true; false; true; true; true; true; true; true; true; false; true; true; true; true; false; true; true; true; true; true; true; false; true; true; true; true; true; true; true; true; true; true; true; true; true; true; true; false; false; false; false; false; false; false; false; false; false; true; true; true; true; true; true; true; true; true; true; true; true; false; true; false; true; true; true; true; true; true; true; true; false; false; true |]
let private typedBranches = [| false; true; true; true; true; true; false; false; true; true; true; true; true; true; true; true; true; true; true; true; true; true; true; true; true; true; true; true; true; true; true; true; false; true; true; true; true; true; false; true; true; true; false; false; true; true; true; true; true; true; true; true; true; false; false; true; true; true |]

type Projection(source: Source, syntax: bool, ?syntaxRoot: System.Lazy<ISyntaxNode>, ?nameOfOperators: System.Lazy<range list>) =
    let gate = obj ()
    let syntaxLinks = lazy (syntaxRoot |> Option.map (fun root -> AnalyzerSyntaxLinks.Index(root.Value)))
    let nameOfOperands =
        lazy
            (match nameOfOperators with
             | Some operators when not operators.Value.IsEmpty ->
                 syntaxLinks.Value |> Option.map (fun links -> links.NameOfOperands(List.map span operators.Value)) |> Option.defaultValue []
             | _ -> [])
    interface IProjection with
        member _.Source = source
        member _.Gate = gate
        member _.IsSyntax = syntax
        member _.ExpressionTypeId = 65
        member _.ReachableKinds = if syntax then syntaxKinds else typedKinds
        member _.Branches = if syntax then syntaxBranches else typedBranches
        member _.IsFromNameOf location = nameOfOperands.Value |> List.exists (fun operand -> AnalyzerSyntaxLinks.contains operand location)
        member _.SyntaxFor node =
            match node with
            | :? IFSharpFile as file -> Some file.Syntax
            | :? IFSharpImplementationFileContents -> syntaxRoot |> Option.map _.Value
            | _ ->
                let kind =
                    match node with
                    | :? IFSharpExpr -> AnalyzerSyntaxLinks.Expression
                    | :? IFSharpImplementationFileDeclarationMemberOrFunctionOrValue -> AnalyzerSyntaxLinks.Binding
                    | :? IFSharpImplementationFileDeclarationEntity -> AnalyzerSyntaxLinks.Entity
                    | _ -> AnalyzerSyntaxLinks.Other
                syntaxLinks.Value |> Option.bind (fun links -> links.Find(node.Span, kind))
        member _.Normalize(typeId, value) =
            if syntax then AnalyzerSyntaxAdapters.normalize typeId value else AnalyzerTypedAdapters.normalize typeId value
        member _.Describe(typeId, value, fallback) =
            if syntax then AnalyzerSyntaxAdapters.describe typeId value fallback else AnalyzerTypedAdapters.describe typeId value fallback
        member _.Collect(typeId, value, collector) =
            if syntax then AnalyzerSyntaxAdapters.collect typeId value collector else AnalyzerTypedAdapters.collect typeId value collector
        member _.Wrap frame =
            if syntax then AnalyzerSyntaxAdapters.wrap frame else AnalyzerTypedAdapters.wrap frame
        member this.AdaptNode(typeId, _value) =
            let rawSyntax = typeId < 65
            let projection = if rawSyntax = syntax then this else Projection(source, rawSyntax)
            Frame(projection, typeId, _value, None, 0, 0, Range.range0).Node

let syntaxView (input: FSharp.Compiler.Syntax.ParsedInput) source =
    View<ISyntaxNode>(Frame(Projection(source, true), 4, input, None, 0, 0, Range.range0))

let fileView (file: FileData) source syntax =
    let data = FileViewData(file, syntax)
    let projection = Projection(source, false, syntaxRoot = syntax, nameOfOperators = file.NameOfOperators)
    View<IExprNode>(Frame(projection, 71, data, None, 0, 0, Range.rangeN source.FileName 1))

let declarationView (data: DeclarationData) source syntax =
    let projection = Projection(source, false, syntaxRoot = syntax)
    View<IExprNode>(Frame(projection, 73, DeclarationViewData(data), None, 0, 0, Range.rangeN source.FileName 1))

let signatureView (data: ProjectSignatureData) =
    Frame(Projection(emptySource, false), 70, data, None, 0, 0, Range.rangeCmdArgs).Node :?> IFSharpProjectSignature

let projectView (data: ProjectData) =
    Frame(Projection(emptySource, false), 70, data, None, 0, 0, Range.rangeCmdArgs).Node :?> IFSharpProject
