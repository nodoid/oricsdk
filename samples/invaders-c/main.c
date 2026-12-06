/* ORIC INVADERS in C - built with "oric cc main.c fast.s -o INVADERS.tap".
 *
 * fast.s holds the hot screen loops (clear, alien rows) and is called through
 * the shared C/assembly ABI.
 *
 * Controls: LEFT/RIGHT arrows move, SPACE fires.
 * The keyboard is scanned the way the ROM does it: the column is selected through
 * AY-3-8912 register 14, latched by writes to the VIA PCR, and PB3 reads 1 when a
 * key in the selected column is down.
 */

#define SCREEN   0xBB80
#define VIA_ORB  0x0300
#define VIA_DDRB 0x0302
#define VIA_PCR  0x030C
#define VIA_ORA  0x030F

#define PLAYER_ROW 24
#define ALIEN_CHAR 65
#define PLAYER_CHAR 94
#define BULLET_CHAR 124
#define SPACE_CHAR 32

char *screen;
int shipCol;
int bulletRow;
int bulletCol;
int bulletActive;
int score;
int alienCount;
int alienBaseX;
int alienBaseY;
int alienDir;
int tick;
char aliens[40];

/* fast.s */
void fast_clear(void);
void asm_row(int baseY, int baseX, int row, char *alive, char ch);

void putChar(int row, int col, char ch)
{
    screen[row * 40 + col] = ch;
}

void putString(int row, int col, char *text)
{
    while (*text) {
        putChar(row, col, *text);
        text++;
        col++;
    }
}

void putByte(int row, int col, int value)
{
    putChar(row, col, 48 + value / 10);
    putChar(row, col + 1, 48 + value % 10);
}

void clearScreen(void)
{
    fast_clear();
}

/* Returns non-zero while a key in the given column is down. */
char scanKey(char column)
{
    char value;
    *(char *)VIA_ORA = 0x0E;
    *(char *)VIA_PCR = 0xFF;
    *(char *)VIA_PCR = 0xDD;
    *(char *)VIA_ORA = column;
    *(char *)VIA_PCR = 0xFD;
    *(char *)VIA_PCR = 0xDD;
    *(char *)VIA_ORB = 0xFC;
    value = *(char *)VIA_ORB;
    return value & 8;
}

int alienIndex(int row, int col)
{
    return row * 8 + col;
}

void eraseAliens(int baseX, int baseY)
{
    int row;
    for (row = 0; row < 5; row++) {
        asm_row(baseY, baseX, row, aliens, SPACE_CHAR);
    }
}

void drawAliens(void)
{
    int row;
    for (row = 0; row < 5; row++) {
        asm_row(alienBaseY, alienBaseX, row, aliens, ALIEN_CHAR);
    }
}

void drawHud(void)
{
    putString(0, 0, "SCORE ");
    putByte(0, 6, score);
    putString(0, 10, "ALIENS ");
    putByte(0, 17, alienCount);
}

void moveShip(int direction)
{
    if (direction != 0) {
        putChar(PLAYER_ROW, shipCol, SPACE_CHAR);
        shipCol = shipCol + direction;
        if (shipCol < 1) {
            shipCol = 1;
        }
        if (shipCol > 38) {
            shipCol = 38;
        }
        putChar(PLAYER_ROW, shipCol, PLAYER_CHAR);
    }
}

void updateBullet(void)
{
    int row;
    int col;
    int hit;

    if (!bulletActive) {
        return;
    }

    putChar(bulletRow, bulletCol, SPACE_CHAR);
    bulletRow--;

    if (bulletRow < 2) {
        bulletActive = 0;
        return;
    }

    hit = 0;
    for (row = 0; row < 5; row++) {
        for (col = 0; col < 8; col++) {
            if (aliens[alienIndex(row, col)]
                && alienBaseY + row * 2 == bulletRow
                && alienBaseX + col * 4 == bulletCol) {
                aliens[alienIndex(row, col)] = 0;
                alienCount--;
                score++;
                hit = 1;
            }
        }
    }

    if (hit) {
        bulletActive = 0;
        putChar(bulletRow, bulletCol, SPACE_CHAR);
        drawHud();
        if (alienCount == 0) {
            putString(12, 15, "YOU WIN");
            for (;;) { }
        }
        return;
    }

    putChar(bulletRow, bulletCol, BULLET_CHAR);
}

void updateAliens(void)
{
    int oldX;
    int oldY;
    int drop;

    tick++;
    if (tick < 14) {
        return;
    }
    tick = 0;

    oldX = alienBaseX;
    oldY = alienBaseY;
    eraseAliens(oldX, oldY);

    drop = 0;
    if (alienDir == 0) {
        if (alienBaseX >= 10) {
            alienDir = 1;
            drop = 1;
        } else {
            alienBaseX++;
        }
    } else {
        if (alienBaseX <= 2) {
            alienDir = 0;
            drop = 1;
        } else {
            alienBaseX--;
        }
    }

    if (drop) {
        alienBaseY = alienBaseY + 2;
    }

    if (alienBaseY >= 16) {
        putString(12, 14, "GAME OVER");
        for (;;) { }
    }

    drawAliens();
}

void delay(void)
{
    int i;
    int j;
    for (i = 0; i < 60; i++) {
        for (j = 0; j < 20; j++) {
        }
    }
}

void init(void)
{
    int i;

    screen = (char *)SCREEN;
    clearScreen();

    *(char *)VIA_DDRB = 0xF7;
    *(char *)VIA_ORB = 0xFC;

    shipCol = 20;
    bulletActive = 0;
    score = 0;
    alienCount = 40;
    alienBaseX = 4;
    alienBaseY = 4;
    alienDir = 0;
    tick = 0;

    for (i = 0; i < 40; i++) {
        aliens[i] = 1;
    }

    drawHud();
    drawAliens();
    putChar(PLAYER_ROW, shipCol, PLAYER_CHAR);
}

int main(void)
{
    init();

    for (;;) {
        if (scanKey(0xDF)) {
            moveShip(-1);
        }
        if (scanKey(0x7F)) {
            moveShip(1);
        }
        if (scanKey(0xFE) && !bulletActive) {
            bulletCol = shipCol;
            bulletRow = PLAYER_ROW - 1;
            bulletActive = 1;
            putChar(bulletRow, bulletCol, BULLET_CHAR);
        }

        updateBullet();
        updateAliens();
        delay();
    }
}
