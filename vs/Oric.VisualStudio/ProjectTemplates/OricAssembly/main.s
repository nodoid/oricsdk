; $safeprojectname$ - Oric SDK for .NET
;
; Build with Build > Build Solution (Ctrl+Shift+B). The TAP file lands in
; bin\Debug\ and can be run with: dotnet build -t:Execute
;
; Text mode screen: 40 x 28 bytes at $BB80. Row 0 holds per-column attributes,
; so the first printable row starts at $BBA8.

#define SCREEN   $BB80
#define ROW_1    $BBA8

main
        lda #$07                ; white ink on black paper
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
        rts                     ; return to the ROM

message
        .text "HELLO ORIC"
        .byte 0
