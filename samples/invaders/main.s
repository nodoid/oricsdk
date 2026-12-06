; ORIC INVADERS - a small text mode game for the Oric-1/Atmos.
;
; Controls: LEFT/RIGHT arrows move, SPACE fires, Q quits the emulator.
; The keyboard is scanned exactly like the ROM does it: the column is selected
; through AY-3-8912 register 14 (latched by the VIA PCR), the row is driven on
; VIA port B bits 0-2, and PB3 reads 1 when the key is down.

#define SCREEN      $BB80
#define VIA_ORB     $0300
#define VIA_DDRB    $0302
#define VIA_DDRA    $0303
#define VIA_PCR     $030C
#define VIA_ORA     $030F

#define PLAYER_ROW  24
#define ALIEN_CHAR  65          ; 'A'
#define PLAYER_CHAR 94          ; '^'
#define BULLET_CHAR 124         ; '|'
#define SPACE_CHAR  32

    .zero

playerCol       .dsb 1
oldPlayerCol    .dsb 1
bulletRow       .dsb 1
bulletCol       .dsb 1
bulletActive    .dsb 1
alienBaseX      .dsb 1
alienBaseY      .dsb 1
oldBaseX        .dsb 1
oldBaseY        .dsb 1
alienDir        .dsb 1
alienTick       .dsb 1
alienDelay      .dsb 1
alienCount      .dsb 1
score           .dsb 1
idxTmp          .dsb 1
rowIdx          .dsb 1
colIdx          .dsb 1
charTmp         .dsb 1
colTmp          .dsb 1
rowTmp          .dsb 1
tmpLo           .dsb 1
tmpHi           .dsb 1
ptr             .dsb 2
strPtr          .dsb 2
scanValue       .dsb 1
tmpA            .dsb 1
alienAlive      .dsb 40

    .text

main
    jsr Init
GameLoop
    jsr ReadInput
    jsr MovePlayer
    jsr UpdateBullet
    jsr UpdateAliens
    jsr Delay
    jmp GameLoop

; ---------------------------------------------------------------- setup

Init
    jsr ClearScreen
    lda #%11110111          ; PB0-2 outputs, PB3 input for the key sense line
    sta VIA_DDRB
    lda #$FF
    sta VIA_DDRA
    lda #%11111100
    sta VIA_ORB

    lda #20
    sta playerCol
    sta oldPlayerCol
    lda #4
    sta alienBaseX
    sta oldBaseX
    lda #4
    sta alienBaseY
    sta oldBaseY
    lda #0
    sta alienDir
    sta alienTick
    sta score
    sta bulletActive
    lda #15
    sta alienDelay
    lda #40
    sta alienCount

    ldx #0
    lda #1
FillAliens
    sta alienAlive,x
    inx
    cpx #40
    bne FillAliens

    jsr DrawHud
    jsr DrawAliens
    jsr DrawPlayer
    rts

; ---------------------------------------------------------------- input

ReadInput
    lda #$DF                ; PA5 = LEFT arrow
    jsr ScanKey
    beq NoLeft
    lda playerCol
    cmp #2
    bcc NoLeft
    dec playerCol
NoLeft
    lda #$7F                ; PA7 = RIGHT arrow
    jsr ScanKey
    beq NoRight
    lda playerCol
    cmp #38
    bcs NoRight
    inc playerCol
NoRight
    lda #$FE                ; PA0 = SPACE
    jsr ScanKey
    beq NoFire
    lda bulletActive
    bne NoFire
    lda playerCol
    sta bulletCol
    lda #PLAYER_ROW-1
    sta bulletRow
    lda #1
    sta bulletActive
NoFire
    rts

; Selects the keyboard column in A (active low) and sets row 4.
; Returns Z=0 and A=$08 when the key is down.
ScanKey
    sta scanValue
    lda #$0E
    sta VIA_ORA
    lda #$FF                ; BDIR=1, BC1=1: latch the register number
    sta VIA_PCR
    lda #$DD                ; inactive
    sta VIA_PCR
    lda scanValue
    sta VIA_ORA
    lda #$FD                ; BDIR=1, BC1=0: write the data byte
    sta VIA_PCR
    lda #$DD                ; inactive
    sta VIA_PCR

    lda #%11111100          ; row 4 (the arrows and space), PB3 high
    sta VIA_ORB
    ldx #8
ScanDelay
    dex
    bne ScanDelay
    lda VIA_ORB
    and #$08
    rts

; ---------------------------------------------------------------- player

MovePlayer
    lda playerCol
    cmp oldPlayerCol
    beq PlayerDone
    lda #SPACE_CHAR
    ldx oldPlayerCol
    ldy #PLAYER_ROW
    jsr PutChar
    lda #PLAYER_CHAR
    ldx playerCol
    ldy #PLAYER_ROW
    jsr PutChar
    lda playerCol
    sta oldPlayerCol
PlayerDone
    rts

DrawPlayer
    lda #PLAYER_CHAR
    ldx playerCol
    ldy #PLAYER_ROW
    jsr PutChar
    rts

; ---------------------------------------------------------------- bullet

UpdateBullet
    lda bulletActive
    beq BulletDone
    lda #SPACE_CHAR
    ldx bulletCol
    ldy bulletRow
    jsr PutChar
    dec bulletRow
    lda bulletRow
    cmp #3
    bcs BulletDraw
    lda #0
    sta bulletActive
    rts
BulletDraw
    lda #BULLET_CHAR
    ldx bulletCol
    ldy bulletRow
    jsr PutChar
    jsr CheckHit
BulletDone
    rts

CheckHit
    lda bulletRow
    sec
    sbc alienBaseY
    bcc HitDone
    and #1
    bne HitDone
    lsr a
    cmp #5
    bcs HitDone
    sta rowIdx

    ; A shot lands if it is within one column of an alien.
    lda bulletCol
    sec
    sbc alienBaseX
    bcc HitDone
    clc
    adc #1
    sta tmpA
    and #%00000011
    cmp #3
    beq HitDone
    lda tmpA
    lsr a
    lsr a
    cmp #8
    bcs HitDone
    sta colIdx

    lda rowIdx
    asl a
    asl a
    asl a
    clc
    adc colIdx
    tax
    lda alienAlive,x
    beq HitDone

    lda #0
    sta alienAlive,x
    dec alienCount
    inc score

    ; Erase the bullet and the alien it hit (they may be one cell apart).
    lda #SPACE_CHAR
    ldx bulletCol
    ldy bulletRow
    jsr PutChar
    lda #SPACE_CHAR
    ldx colIdx
    lda colIdx
    asl a
    asl a
    clc
    adc alienBaseX
    tax
    lda rowIdx
    asl a
    clc
    adc alienBaseY
    tay
    lda #SPACE_CHAR
    jsr PutChar

    lda #0
    sta bulletActive
    jsr DrawHud
    jsr UpdateSpeed
HitDone
    rts

; ---------------------------------------------------------------- aliens

UpdateAliens
    inc alienTick
    lda alienTick
    cmp alienDelay
    bcc AliensDone
    lda #0
    sta alienTick

    lda alienBaseX
    sta oldBaseX
    lda alienBaseY
    sta oldBaseY
    jsr EraseAliens

    lda alienDir
    bne MoveLeft

    lda alienBaseX
    cmp #10
    bcs TurnLeft
    inc alienBaseX
    jmp AliensDrawn

MoveLeft
    lda alienBaseX
    cmp #2
    bcc TurnRight
    dec alienBaseX
    jmp AliensDrawn

TurnLeft
    lda #1
    sta alienDir
    jsr DropAliens
    jmp AliensDrawn

TurnRight
    lda #0
    sta alienDir
    jsr DropAliens

AliensDrawn
    jsr DrawAliens
    jsr CheckInvasion
AliensDone
    rts

DropAliens
    lda alienBaseY
    clc
    adc #2
    sta alienBaseY
    rts

CheckInvasion
    lda alienBaseY
    cmp #16
    bcc NoInvasion
    lda #<GameOverText
    sta strPtr
    lda #>GameOverText
    sta strPtr+1
    ldx #15
    ldy #26
    jsr PrintString
    jmp Hang
NoInvasion
    lda alienCount
    bne NotWon
    lda #<YouWinText
    sta strPtr
    lda #>YouWinText
    sta strPtr+1
    ldx #16
    ldy #26
    jsr PrintString
    jmp Hang
NotWon
    rts

Hang
    jmp Hang

UpdateSpeed
    lda alienCount
    cmp #21
    bcs SlowSpeed
    cmp #11
    bcs MediumSpeed
    lda #3
    sta alienDelay
    rts
MediumSpeed
    lda #5
    sta alienDelay
    rts
SlowSpeed
    lda #8
    sta alienDelay
    rts

EraseAliens
    ldx #0
EraseLoop
    lda alienAlive,x
    beq EraseNext
    stx idxTmp
    txa
    and #%00000111
    asl a
    asl a
    clc
    adc oldBaseX
    sta colTmp
    txa
    lsr a
    lsr a
    lsr a
    asl a
    clc
    adc oldBaseY
    sta rowTmp
    lda #SPACE_CHAR
    ldx colTmp
    ldy rowTmp
    jsr PutChar
    ldx idxTmp
EraseNext
    inx
    cpx #40
    bne EraseLoop
    rts

DrawAliens
    ldx #0
DrawLoop
    lda alienAlive,x
    beq DrawNext
    stx idxTmp
    txa
    and #%00000111
    asl a
    asl a
    clc
    adc alienBaseX
    sta colTmp
    txa
    lsr a
    lsr a
    lsr a
    asl a
    clc
    adc alienBaseY
    sta rowTmp
    lda #ALIEN_CHAR
    ldx colTmp
    ldy rowTmp
    jsr PutChar
    ldx idxTmp
DrawNext
    inx
    cpx #40
    bne DrawLoop
    rts

; ---------------------------------------------------------------- screen

ClearScreen
    lda #<SCREEN
    sta ptr
    lda #>SCREEN
    sta ptr+1
    lda #SPACE_CHAR
    ldy #0
    ldx #4
ClearPage
    sta (ptr),y
    iny
    bne ClearPage
    inc ptr+1
    dex
    bne ClearPage
    ; The screen is 1120 bytes: 4 pages plus 96 more.
    ldx #96
ClearRest
    sta (ptr),y
    iny
    dex
    bne ClearRest
    rts

DrawHud
    lda #<ScoreText
    sta strPtr
    lda #>ScoreText
    sta strPtr+1
    ldx #0
    ldy #0
    jsr PrintString

    lda score
    ldx #6
    ldy #0
    jsr PrintByte

    lda #<AliensText
    sta strPtr
    lda #>AliensText
    sta strPtr+1
    ldx #9
    ldy #0
    jsr PrintString

    lda alienCount
    ldx #16
    ldy #0
    jsr PrintByte
    rts

; A=character, X=column, Y=row. Clobbers A and Y, keeps X.
PutChar
    sta charTmp
    stx colTmp
    sty rowTmp
    lda #0
    sta tmpHi
    lda rowTmp
    asl a
    rol tmpHi               ; *2
    asl a
    rol tmpHi               ; *4
    asl a
    rol tmpHi               ; *8
    sta tmpLo
    asl a
    rol tmpHi               ; *16
    asl a
    rol tmpHi               ; *32
    clc
    adc tmpLo               ; *40
    sta tmpLo
    lda tmpHi
    adc #0
    sta tmpHi
    lda tmpLo
    clc
    adc #<SCREEN
    sta ptr
    lda tmpHi
    adc #>SCREEN
    sta ptr+1
    ldy colTmp
    lda charTmp
    sta (ptr),y
    rts

; strPtr points at a zero terminated string, X=column, Y=row.
PrintString
    stx colTmp
    sty rowTmp
PrintLoop
    ldy #0
    lda (strPtr),y
    beq PrintDone
    ldx colTmp
    ldy rowTmp
    jsr PutChar
    inc strPtr
    bne PrintNoCarry
    inc strPtr+1
PrintNoCarry
    inc colTmp
    jmp PrintLoop
PrintDone
    rts

; A = 0..99, X=column, Y=row. Prints two decimal digits.
PrintByte
    sta tmpA
    stx colTmp
    sty rowTmp
    lda tmpA
    ldx #0
ByteTens
    cmp #10
    bcc ByteTensDone
    sbc #10
    inx
    jmp ByteTens
ByteTensDone
    stx charTmp
    clc
    adc #48
    sta tmpA
    lda charTmp
    clc
    adc #48
    ldx colTmp
    ldy rowTmp
    jsr PutChar
    lda tmpA
    ldx colTmp
    inx
    ldy rowTmp
    jsr PutChar
    rts

; ---------------------------------------------------------------- timing

Delay
    ldx #50
DelayOuter
    ldy #30
DelayInner
    dey
    bne DelayInner
    dex
    bne DelayOuter
    rts

ScoreText   .asciz "SCORE "
AliensText  .asciz "ALIENS "
GameOverText .asciz "GAME OVER"
YouWinText   .asciz "YOU WIN"
