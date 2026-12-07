; Oric SDK for .NET - starter program
;
; Build:  dotnet build
; Run:    dotnet build -t:Execute      (needs Oricutron, or set ORIC_EMULATOR)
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
        rts                     ; back to the ROM / BASIC

message
        .text "ORIC SDK .NET"
        .byte 0
