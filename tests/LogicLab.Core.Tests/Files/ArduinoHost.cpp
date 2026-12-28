// Runs LogicLabEepromWriter.ino on a PC: an Arduino Uno's pins and serial port, with two 74HC595s and an AT28C256 on them
// that follow the chip's datasheet, its timing included. The serial port is this program's input and output.
//
// Arguments: a file with the chip's first contents (it is written back at the end), then any of
//   protected   the chip starts with software data protection on
//   absent      there is no chip
//   readonly    it does not take what is written
//   noprotect   a chip that knows no protection commands, and takes them for data

#include <cstdint>
#include <cstdio>
#include <cstdlib>
#include <cstring>
#include <vector>
#ifdef _WIN32
#include <fcntl.h>
#include <io.h>
#endif

typedef uint8_t byte;
typedef uint16_t word;
static word makeWord(int high, int low) { return (word)(high << 8 | low); }
#define word(high, low) makeWord(high, low)
#define highByte(w) ((uint8_t)((w) >> 8))
#define lowByte(w) ((uint8_t)((w) & 0xFF))
#define _BV(b) (1 << (b))
#define F(text) text
#define HEX 16
#define __AVR_ATmega328P__ 1

static double now = 0;               // microseconds
static void pinsChanged();

[[noreturn]] static void fail(const char* what) {
  fprintf(stderr, "%s\n", what);
  printf("E broken: %s\n", what);
  fflush(stdout);
  exit(3);
}

// A port register. On a 16 MHz AVR a change takes two cycles.
struct Register {
  uint8_t value = 0;
  operator uint8_t() const { return value; }
  Register& operator=(int v) { value = (uint8_t)v; now += 0.125; pinsChanged(); return *this; }
  Register& operator|=(int v) { return *this = value | v; }
  Register& operator&=(int v) { return *this = value & v; }
};
static Register PORTB, PORTC, PORTD, DDRB, DDRC, DDRD;

// ---- The shift registers ----

static uint16_t stages = 0xFFFF, address595 = 0xFFFF;
static uint8_t lastD = 0;
static double addressed = 0;         // when the address last changed

// ---- The EEPROM ----

static uint8_t memory[32768];
static bool isProtected = false, absent = false, readOnly = false, noProtect = false;
struct Load { uint16_t at; uint8_t data; };
static std::vector<Load> loads;
static uint8_t lastData = 0;
static double lastLoad = 0, busyUntil = 0, weFell = 0;
static bool lastWe = true;
static uint16_t latched;

static void commit() {
  if (loads.empty() || now - lastLoad <= 150) return;
  busyUntil = lastLoad + 150 + 5000;
  auto is = [&](size_t i, uint16_t at, uint8_t data) { return i < loads.size() && loads[i].at == at && loads[i].data == data; };
  size_t from = 0;
  bool allowed = !isProtected;
  if (!noProtect && is(0, 0x5555, 0xAA) && is(1, 0x2AAA, 0x55)) {
    if (is(2, 0x5555, 0xA0)) { isProtected = true; allowed = true; from = 3; }
    else if (is(2, 0x5555, 0x80) && is(3, 0x5555, 0xAA) && is(4, 0x2AAA, 0x55) && is(5, 0x5555, 0x20)) { isProtected = false; allowed = true; from = 6; }
  }
  for (size_t i = from; i < loads.size(); i++) {
    if (!noProtect && loads[i].at >> 6 != loads[from].at >> 6) fail("bytes of two pages in one write");
    if (allowed && !readOnly) memory[loads[i].at] = loads[i].data;
  }
  loads.clear();
}

static bool outputEnabled() { return !(address595 & 0x8000); }
static bool writeEnabled() { return (DDRC & 1) && !(PORTC & 1); } // the resistor holds it high until then
static bool chipDrives() { return !absent && outputEnabled() && !writeEnabled(); }

static uint8_t chipData() {
  commit();
  // Until it is done, the chip gives the last byte with its top bit turned over.
  return !loads.empty() || now < busyUntil ? lastData ^ 0x80 : memory[address595 & 0x7FFF];
}

static uint8_t arduinoData() { return (uint8_t)(PORTD >> 5 | PORTB << 3); }
static uint8_t arduinoDrives() { return (uint8_t)(DDRD >> 5 | DDRB << 3); }

static void pinsChanged() {
  uint8_t d = PORTD & DDRD;
  if ((d & 8) && !(lastD & 8)) stages = (uint16_t)(stages << 1 | (d >> 2 & 1));
  if ((d & 16) && !(lastD & 16)) { address595 = stages; addressed = now; }
  lastD = d;
  if (chipDrives() && arduinoDrives()) fail("the Arduino and the EEPROM both drive the data lines");

  bool we = !writeEnabled();
  if (we == lastWe) return;
  lastWe = we;
  if (absent) return;
  if (!we) {
    commit();
    if (outputEnabled()) fail("WE went low with OE low");
    latched = address595 & 0x7FFF;
    weFell = now;
    return;
  }
  if (now - weFell < 0.5) fail("the write pulse is too short");
  if (now < busyUntil) fail("a write while the chip was busy");
  if (arduinoDrives() != 0xFF) fail("a write with nothing on the data lines");
  lastData = arduinoData();
  loads.push_back({latched, lastData});
  lastLoad = now;
}

struct InputPins {
  bool high;
  operator uint8_t() const {
    now += 0.0625;
    if (chipDrives() && now - addressed < 0.5) fail("a read before the chip had time to answer");
    uint8_t bus = chipDrives() ? chipData() : 0xFF;
    return high ? (uint8_t)(bus >> 3) : (uint8_t)(bus << 5);
  }
};
static InputPins PINB{true}, PIND{false};

// ---- Time and the serial port ----

static void delayMicroseconds(unsigned us) { if (us > 1) now += us; } // as on a 16 MHz Arduino, where 1 is no wait at all
static void delay(unsigned long ms) { now += ms * 1000.0; }
static unsigned long millis() { now += 1; return (unsigned long)(now / 1000); }

struct SerialPort {
  int next = -2;
  void begin(long) {}
  int available() {
    fflush(stdout);
    if (next == -2) next = getchar();
    now += 87;                       // a character at 115200 baud
    return next == EOF ? 0 : 1;
  }
  int read() { int c = next; next = -2; return c; }
  void print(const char* text) { fputs(text, stdout); }
  void print(char c) { putchar(c); }
  void print(int value, int) { printf("%X", value); }
  void println(const char* text) { printf("%s\r\n", text); }
  void println() { printf("\r\n"); }
};
static SerialPort Serial;

#include "sketch.ino"

int main(int count, char** arguments) {
#ifdef _WIN32
  _setmode(_fileno(stdout), _O_BINARY);
#endif
  for (int i = 2; i < count; i++) {
    isProtected |= !strcmp(arguments[i], "protected");
    absent |= !strcmp(arguments[i], "absent");
    readOnly |= !strcmp(arguments[i], "readonly");
    noProtect |= !strcmp(arguments[i], "noprotect");
  }
  FILE* file = fopen(arguments[1], "rb");
  if (!file || fread(memory, 1, sizeof memory, file) != sizeof memory) fail("no contents");
  fclose(file);
  setup();
  loop();                            // comes back when the input ends
  now += 1000;
  commit();
  file = fopen(arguments[1], "wb");
  fwrite(memory, 1, sizeof memory, file);
  fclose(file);
}
