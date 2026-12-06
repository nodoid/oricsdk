; fast.s - speed-critical inner loops for the C Invaders sample.
;
; void fast_clear(void)
; void asm_row(int baseY, int baseX, int row, char *alive, char ch)
;
; Arguments follow the C ABI: __arg0/1 baseY, __arg2/3 baseX, __arg4/5 row,
; __arg6/7 alive pointer, __arg8/9 ch. The screen is 40 columns at $BB80.

SCREEN = $BB80

    .zero

rowValue .dsb 1
offLo    .dsb 1
offHi    .dsb 1
mulLo    .dsb 1
mulHi    .dsb 1
addrLo   .dsb 1
addrHi   .dsb 1
alivePtr .dsb 2
colIndex .dsb 1

    .text

; Fill all 1120 screen bytes with spaces without a call per byte.
fast_clear
    ldx #0
clearLoop
    lda #32
    sta SCREEN,x
    sta SCREEN+256,x
    sta SCREEN+512,x
    sta SCREEN+768,x
    inx
    bne clearLoop
    ldx #0
clearTail
    lda #32
    sta SCREEN+1024,x
    inx
    cpx #96
    bne clearTail
    rts

; Draw ch at the eight alien cells of one row, skipping dead aliens.
asm_row
    ; rowValue = baseY + row * 2
    lda __arg4
    asl a
    clc
    adc __arg0
    sta rowValue

    ; offset = rowValue * 40 = (rowValue * 8) + (rowValue * 32)
    lda rowValue
    asl a
    rol offHi
    asl a
    rol offHi
    asl a
    rol offHi
    sta offLo

    sta mulLo
    lda offHi
    sta mulHi
    asl mulLo
    rol mulHi
    asl mulLo
    rol mulHi

    clc
    lda mulLo
    adc offLo
    sta mulLo
    lda mulHi
    adc offHi
    sta mulHi

    ; addr = SCREEN + offset + baseX
    clc
    lda mulLo
    adc __arg2
    adc #<SCREEN
    sta addrLo
    lda mulHi
    adc #>SCREEN
    sta addrHi

    ; alive pointer for this row
    lda __arg4
    asl a
    asl a
    asl a
    clc
    adc __arg6
    sta alivePtr
    lda __arg7
    adc #0
    sta alivePtr+1

    lda #0
    sta colIndex
rowLoop
    ldy colIndex
    lda (alivePtr),y
    beq cellDone

    lda __arg8
    ldy #0
    sta (addrLo),y

cellDone
    clc
    lda addrLo
    adc #4
    sta addrLo
    lda addrHi
    adc #0
    sta addrHi

    inc colIndex
    lda colIndex
    cmp #8
    bne rowLoop
    rts
