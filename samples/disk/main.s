; ---------------------------------------------------------------------------
; Disk demo - builds a Sedoric disk image with an auto-exec INIST ("CLS:GAME").
;
;   dotnet build samples/disk -t:OricDsk
;   oric dsk-info samples/disk/bin/Debug/GAME.dsk
;
; Boot a Sedoric Master disk in drive A with this image in drive B: Sedoric
; runs the INIST commands, which load and start GAME.COM.
; ---------------------------------------------------------------------------

#define SCREEN          $BB80
#define ROW             $BBA8          ; first printable row (row 0 is attributes)
#define WHITE_ON_BLACK  $07

main
        ; Colour the attribute row: white ink on black paper.
        lda #WHITE_ON_BLACK
        ldx #0
.attributes
        sta SCREEN,x
        inx
        cpx #40
        bne .attributes

        ; Print the banner.
        ldx #0
.copy
        lda banner,x
        beq frame
        sta ROW,x
        inx
        bne .copy

        ; Draw a simple underline made of the Oric's block character.
frame
        lda #$5F                       ; graphics block character
        ldx #0
.underline
        sta ROW+40,x
        inx
        cpx #12
        bne .underline

        rts

banner
        .text "ORIC DSK .NET"
        .byte 0
