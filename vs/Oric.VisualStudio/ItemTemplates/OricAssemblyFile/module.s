; Oric assembly module

        .text

; Call this from main with JSR, or define 'main' here instead.
module_entry
        lda #$07                ; white ink, black paper
        sta $BB80               ; attribute row, column 0
        rts
