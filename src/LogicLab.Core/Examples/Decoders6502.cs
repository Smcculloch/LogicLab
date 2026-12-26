namespace LogicLab.Core.Examples;

/// <summary>
/// The ANDs in the decoders of the 6502 made of gates, worked out from <see cref="Microcode6502"/> by the tests: do not edit
/// (see Microcode6502Tests). Each line has the bits of the instruction, bit 7 first, for the steps with the number of the step
/// before them, and the lines it switches on. A dash is a bit that does not matter.
/// </summary>
internal static class Decoders6502
{
    public const string Operation = """
        ------11 BR PMask QB
        --01-0-- C1
        --1---01 AR QD CC FNz
        --1--11- C1 Rot
        --1--110 FNz
        --1100-- AR CC
        -00---01 PA Or
        -00-00-- PA Or
        -000101- AR FNz
        -01----- Inv Rot
        -1----01 PA QD FNz
        -1---11- BR QB
        -1-100-- PA FNz
        -10---0- C1
        -101101- Or St
        -11---01 Add Dec FC FV
        -111-0-- QD
        -11100-- Add Dec FC FV
        0-----01 AR PA QD FNz
        0-----11 Bic
        0----11- BR QB
        0--0--00 Or
        0--0101- AR PA FNz FC
        0--100-- AR PA QD FNz
        0-00-000 St
        0-01--00 Bic
        0-1-1-0- QD
        00---100 PA FZand
        00---110 Shl FNz FC
        00--101- AR PA FNz
        00-0--10 Shl
        00-1-000 FlC
        00-1101- Add
        000--000 QFlags
        000--1-0 BR QB
        001---0- QD And
        001--100 FNv
        001-00-- And
        0010-000 FP
        01---110 Shr FNz FC
        01-0--10 Shr
        01-1-000 FlI
        010---0- PA
        010---01 Eor
        010-00-- Eor
        0101101- PY
        011--100 Or St
        011010-- AR Rot FNz
        0111101- YR Or FNz
        1-----11 Or
        1-0-0-00 PY
        1-0-101- PX
        1-00--00 PY
        1-001000 YR Add
        1-11101- XR Or FNz
        10-----1 Or
        10---1-- Or
        10-0-000 YR Inv FNz
        100-0-0- St
        100-0110 PX St
        100-11-- St
        1000--10 PX Or
        100010-1 QD FZand
        1001--01 St
        1001-000 AR PY Or FNz
        10010--0 St
        1001101- SR Or
        101--100 YR QD FNz
        101--110 XR QD
        101-0--0 QD Or FNz
        1010--10 XR FNz
        101010-0 PA Or
        1011-000 FlV
        1011101- PS
        11----01 Add Inv FC
        11---1-0 Add
        11---10- QD Inv
        11--00-- QD Add Inv
        11--110- FC
        11-0--0- Add FNz
        11-00-0- FC
        11-1-000 FlD
        11-100-- FC
        110--110 POnes FNz
        1100101- XR Add Inv FNz
        111---00 PX C1
        11101000 XR
        """;

    public const string Steps = """
        --0--1--000 PPcl
        --0--101-0- QH Add
        --010-10110 PY
        --1---0-010 Do
        --1---01001 Do
        --1---1001- QB Or
        --1---11000 Do
        --1--111-00 AdPc HR CK
        --1-0--101- Do
        --11---1000 Do
        --11-10-0-0 Do
        --111-0-0-0 Do
        -00---0---1 QB Or
        -01---10000 PcInc EndNt
        -011---0-00 PcInc
        -1------01- LR C1
        -1-----0-1- AdHl
        -1-----0-11 Lock
        -1-----00-1 AdHl LR BD Add
        -1-----01-- AdHl
        -1-----1--0 BD
        -1----0-0-1 QL
        -1----0-01- AdPc Wait
        -1----1--10 BD
        -1----1-000 AdPc Add
        -1----1-011 AdPc Stop
        -1----11-01 AdPc Add
        -1---0-10-0 AdSp SDec Do
        -1--1--0-00 LR
        -1--1-00-1- Lock
        -1--1-000-0 SInc QD
        -1--100010- Do
        -1-0--00-1- Lock
        -1-0--010-1 Ad7F End
        -1-000-0100 Lock
        -1-01001100 PclR PchD End
        -1-1--0-0-0 AdPc Add
        -1-1--010-- End
        -1-10--0-0- LR
        -1-10-001-0 Do
        -1-11-11-0- AdPc
        -10-----1-- BD
        -10----1-10 HD
        -10----10-1 HD PY
        -10----1101 AdPc HD PX
        -10---00101 Do
        -10---01-10 PcInc
        -10---011-0 AdPc HD
        -10---01101 PcInc
        -10---1--01 LR QL
        -10---1--10 LR
        -10---1-000 PclR PPcl QB EndNx
        -10---10-1- QL Add
        -10--1-10-0 AdSp SInc
        -10--10010- Do
        -10--10110- PcInc
        -10--11---0 LR
        -10-0--110- AdPc PX
        -10-00-1100 PcInc
        -10-0111-0- SkipNc
        -10-1-11-01 SkipNc
        -100--11-01 SkipNc
        -1001111-00 AdNext HD PX QL
        -101--0-0-0 PclR PPcl QB EndNx
        -101--01--0 PcInc
        -11----0100 Do
        -11----10-0 AdSp Do
        -11---0-1-- AdHl
        -11---00-1- Do
        -11---01-01 Do
        -11---1-000 PchR PPch QExt CK End
        -11---100-- HD
        -11---101-1 Do
        -11---11--1 HR QH CK
        -11---11-1- HR CK
        -11--10010- End
        -11--1100-1 SkipNc
        -11--1111-0 QH Add
        -11-0100-00 Write SDec PPch
        -11-0101-0- Do
        -11-1----00 LR
        -11-1--011- Lock
        -11-1-0--10 Lock
        -11-1-100-1 SkipNc
        -11-100-0-0 FP
        -11-11000-0 PclR
        -110---011- Lock
        -110--0--10 Lock
        -110--100-1 SkipNc
        -110-0-1-00 AdHl POnes Or
        -11000-1-00 Lock
        -110000-0-0 PPcl
        -1101111-00 PclL PchR
        -111--0-0-0 PchR PPch QExt CK End
        -111--01-0- Do
        -1110--01-- Do
        -1110-01--0 Do
        -11100-1-00 AdHl Do
        -1111-11-00 PcInc End
        0---11-11-- Add
        0--01-011-0 QL C1
        0-0---0-0-1 PX
        0-0---100-1 C1
        0-0---1010- PX QL Add
        0-0-1---11- PX QL
        0-00----11- PX
        0-00-000--0 PPch
        0-01-0-1--0 PX
        0-0101-1-1- PY
        0-1---00--1 C1
        0-1---100-1 PY QB
        0-1---1111- QH
        001-------- AdPc LD HZero BD
        001-----11- PcInc
        001----0-1- PcInc
        001----01-- PcInc
        001----1-01 PcInc
        001---0-1-- PcInc
        001---00--1 PcInc
        001--0--1-- PcInc
        001-0---1-- PcInc
        001-0-00--- PcInc
        0011----1-- PcInc
        01------111 AdHl
        01----11110 AdPc Add
        01-0--0-0-0 AdSp Or
        01-000000-0 Write SDec
        010-0--11-0 HD QL Add
        010-0111--0 SkipNc
        0100--11110 SkipNc
        0100-011-00 AdPc PcInc POnes
        010010-1-00 HR Or
        1------0-11 Write Lock Or
        1------01-- AdHl QB
        1------01-1 End
        1------0100 Write Lock Or End
        1------1-01 AdHl
        1------1-11 AdPc LR Add
        1-----0--01 AdHl
        1-----0-1-0 AdHl
        1-----0-101 End
        1-----00-1- Write Or End
        1----0--10- AdHl
        1----1---00 HR CK
        1---00-1-00 Lock
        1---111--00 AdPc BD
        1--0----110 AdHl Lock QB
        1--10-----0 AdHl Do
        1--11---1-0 AdHl Lock QB
        1-0---0---1 LR HD
        1-0---01-10 Do
        1-0---10-10 AdHl Do
        1-0---11-01 PcInc Do
        1-0-0--1-0- AdHl Do
        1-0-100--00 PclR SInc QD
        1-0-110-0-0 PchD
        1-1------11 PclRx PPcl QB EndNx
        1-1----0--1 AdHl Do
        1-1----0-1- AdHl End
        1-1----01-- Write Or
        1-1---0--10 Write Or End
        1-1---10--1 PcInc
        1-1---11-10 Do
        1-1--1-1-0- End
        1-1--1-1-00 PclR PchD QB Or
        1-1--100--0 AdPc End
        1-1-0---10- Write QB Or End
        1-1-01---00 PclR PchD QL Or
        1-1-10--0-0 AdSp PchD End
        1-1-110-0-0 PcInc
        100----1-11 PcInc BD PMask QB EndBt
        100---0-0-0 AdSp Or
        100---100-1 AdPc HR QH Add CK
        100---11-1- PcInc BD
        100--111--- PcInc
        100-0---000 Write SDec
        100-000-0-0 QFlags FInt
        101-00--0-0 AdVec PclR QD Or
        11-------10 Write Or End
        11-----1--1 PclL PchR PPch QExt CK End
        110-----0-- End
        110--0--0-- AdVec AdVec1 PchD
        111----1--- End
        111-0------ AdPc
        """;
}
