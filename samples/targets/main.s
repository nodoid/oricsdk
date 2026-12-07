; One source, two machines.
;
; samples/targets/oric1 and samples/targets/telestrat set OricTarget in their
; project file, so the target symbols below pick the message and the tape is
; built for that machine's memory map.
;
; Text mode screen: 40 x 28 bytes at $BB80. Row 0 holds per-column attributes,
; so the first printable row starts at $BBA8.

#define SCREEN   $BB80
#define ROW_1    $BBA8

main
        lda #$07                ; white ink, black paper
        ldx #0
.attributes
        sta SCREEN,x
        inx
        cpx #40
        bne .attributes

        ldx #0
.copy
        lda message,x
        beq done
        sta ROW_1,x
        inx
        bne .copy

done
        jmp done                ; stay resident so 'oric play' can show the result

message
#ifdef ORIC1
        .text "ORIC-1 48K"
#endif
#ifdef ATMOS
        .text "ATMOS 48K"
#endif
#ifdef STRATOS
        .text "STRATOS 64K"
#endif
#ifdef TELESTRAT
        .text "TELESTRAT 64K"
#endif
        .byte 0
