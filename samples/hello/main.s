; ---------------------------------------------------------------------------
; Hello Oric - text mode demo for the Oric SDK for .NET
;
; Build:  dotnet build samples/hello
; Run:    oric run samples/hello/bin/Debug/HELLO.tap
;
; The text screen lives at $BB80 and is 40 x 28 bytes. Its first 40 bytes are
; per-column attributes (ink bits 0-2, paper bits 3-5, blink bit 7), so the
; message is written from the second row at $BBA8.
; ---------------------------------------------------------------------------

#define SCREEN      $BB80
#define TEXT_ROW_1  $BBA8
#define WHITE_ON_BLACK $07

main
        ; Paint the attribute row white on black.
        lda #WHITE_ON_BLACK
        ldx #0
.attributes
        sta SCREEN,x
        inx
        cpx #40
        bne .attributes

        ; Copy the zero terminated message onto the first text row.
        ldx #0
.copy
        lda message,x
        beq done
        sta TEXT_ROW_1,x
        inx
        bne .copy

done
        rts

message
        .text "HELLO ORIC!"
        .byte 0
