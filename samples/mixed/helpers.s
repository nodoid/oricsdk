; helpers.s - assembly called from C, calling back into C.
;
; int asm_multiply(int a, int b)
;   a is in __arg0 (low) / __arg1 (high), b in __arg2 / __arg3
;   result comes back in A (low) / X (high)
; The routine multiplies by repeated addition, then passes the product to the C
; function c_bias with the C_ARG macros from oric_c.inc.

#include "oric_c.inc"

    .zero

mulA    .dsb 2
mulB    .dsb 2
mulR    .dsb 2

    .text

asm_multiply
    lda __arg0
    sta mulA
    lda __arg1
    sta mulA+1
    lda __arg2
    sta mulB
    lda __arg3
    sta mulB+1

    lda #0
    sta mulR
    sta mulR+1

mulLoop
    lda mulB
    ora mulB+1
    beq mulDone

    lda mulR
    clc
    adc mulA
    sta mulR
    lda mulR+1
    adc mulA+1
    sta mulR+1

    lda mulB
    sec
    sbc #1
    sta mulB
    lda mulB+1
    sbc #0
    sta mulB+1
    jmp mulLoop

mulDone
    lda mulR
    ldx mulR+1
    C_ARG0_AX
    jsr c_bias
    rts
