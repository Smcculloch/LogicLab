// LogicLab EEPROM writer
//
// Turns an Arduino into a writer for the 28C256 EEPROM, driven by LogicLab over the USB cable.
// For an Uno R3 or a Nano. Two 74HC595 shift registers give the fifteen address lines.
//
//   D2        data to the first 74HC595 (SER)
//   D3        shift clock of both (SRCLK)
//   D4        output clock of both (RCLK)
//   D5 - D12  the EEPROM's data lines, I/O 0 to I/O 7
//   A0        the EEPROM's WE, with 10k to +5 V so that nothing is written while the Arduino starts
//
// Out of the shift registers, the first one's QA to QH are A0 to A7, the second one's QA to QG are A8 to A14, and
// its QH is the EEPROM's OE. The EEPROM's CE goes to ground.
//
// Commands are lines of text, so you can try them in the Serial Monitor, at 115200 baud with "New Line":
//
//   ?                      says who this is
//   R 0000                 reads 64 bytes from a hexadecimal address, 0000 to 7FC0
//   W 0000 <128 digits> <2 digits>   writes 64 bytes. The last number is the sum of all bytes, address included
//   U                      takes off the chip's protection against writing
//
// Part of LogicLab, https://github.com/Smcculloch/LogicLab. MIT licence.

#if !defined(__AVR_ATmega328P__)
#error "This program drives the pins of an Arduino Uno R3 or Nano directly. Choose one of those boards."
#endif

const byte PAGE_SIZE = 64;    // the chip takes this many bytes at once

char line[150];
byte length = 0;
byte page[PAGE_SIZE];

// ---- The pins ----
// They are set through the processor's own registers, not digitalWrite: the bytes of a page must follow each other
// within 150 millionths of a second.

// Puts out an address. The top bit is the EEPROM's OE: low makes it drive the data lines.
void setAddress(word address, bool read) {
  word bits = read ? address : (address | 0x8000);
  for (byte i = 0; i < 16; i++) {
    if (bits & 0x8000) PORTD |= _BV(2); else PORTD &= ~_BV(2);
    PORTD |= _BV(3);
    PORTD &= ~_BV(3);
    bits <<= 1;
  }
  PORTD |= _BV(4);
  PORTD &= ~_BV(4);
}

void listen() {
  DDRD &= ~0xE0;    // D5 - D7
  DDRB &= ~0x1F;    // D8 - D12
  PORTD &= ~0xE0;
  PORTB &= ~0x1F;
}

void drive(byte data) {
  PORTD = (PORTD & 0x1F) | (byte)(data << 5);
  PORTB = (PORTB & 0xE0) | (data >> 3);
  DDRD |= 0xE0;
  DDRB |= 0x1F;
}

byte readByte(word address) {
  listen();
  setAddress(address, true);
  delayMicroseconds(2);           // the chip needs 0.15. (A delay of 1 comes out as none at all.)
  return (PIND >> 5) | (byte)(PINB << 3);
}

void writeByte(word address, byte data) {
  setAddress(address, false);     // first the EEPROM lets go of the data lines, then we take them
  drive(data);
  PORTC &= ~_BV(0);
  delayMicroseconds(2);
  PORTC |= _BV(0);
}

// The chip is busy for up to 10 ms after a write. Until then it does not give back the last byte as it was written.
bool waitUntilWritten(word address, byte data) {
  unsigned long start = millis();
  do {
    if (readByte(address) == data) return true;
  } while (millis() - start < 25);
  return false;
}

void unlock() {
  writeByte(0x5555, 0xAA);
  writeByte(0x2AAA, 0x55);
  writeByte(0x5555, 0x80);
  writeByte(0x5555, 0xAA);
  writeByte(0x2AAA, 0x55);
  writeByte(0x5555, 0x20);
  listen();
  delay(25);
}

// ---- The commands ----

int digit(char c) {
  if (c >= '0' && c <= '9') return c - '0';
  if (c >= 'A' && c <= 'F') return c - 'A' + 10;
  if (c >= 'a' && c <= 'f') return c - 'a' + 10;
  return -1;
}

// The byte written at a position in the line, or -1.
int byteAt(byte position) {
  int high = digit(line[position]);
  if (high < 0) return -1;
  int low = digit(line[position + 1]);
  return low < 0 ? -1 : high * 16 + low;
}

void printByte(byte value) {
  if (value < 16) Serial.print('0');
  Serial.print(value, HEX);
}

void hello() {
  Serial.println(F("LogicLab EEPROM writer 1"));
}

void readPage(word address) {
  byte sum = highByte(address) + lowByte(address);
  Serial.print(F("D "));
  printByte(highByte(address));
  printByte(lowByte(address));
  Serial.print(' ');
  for (byte i = 0; i < PAGE_SIZE; i++) {
    byte value = readByte(address + i);
    sum += value;
    printByte(value);
  }
  Serial.print(' ');
  printByte(sum);
  Serial.println();
}

// "W 0000 <128 digits> <2 digits>"
void writePage(word address) {
  if (length != 138) { Serial.println(F("E length")); return; }
  byte sum = highByte(address) + lowByte(address);
  for (byte i = 0; i < PAGE_SIZE; i++) {
    int value = byteAt(7 + 2 * i);
    if (value < 0) { Serial.println(F("E digits")); return; }
    page[i] = value;
    sum += page[i];
  }
  if (byteAt(136) != sum) { Serial.println(F("E sum")); return; }

  for (byte i = 0; i < PAGE_SIZE; i++) writeByte(address + i, page[i]);
  if (waitUntilWritten(address + PAGE_SIZE - 1, page[PAGE_SIZE - 1])) Serial.println(F("OK"));
  else Serial.println(F("E chip"));
}

void obey() {
  if (length == 0) return;
  if (line[0] == '?') { hello(); return; }
  if (line[0] == 'U') { unlock(); Serial.println(F("OK")); return; }
  int high = -1, low = -1;
  if (length >= 6) { high = byteAt(2); low = byteAt(4); }
  if (high < 0 || low < 0 || high > 0x7F || low % PAGE_SIZE != 0) { Serial.println(F("E command")); return; }
  word address = word(high, low);
  if (line[0] == 'R') readPage(address);
  else if (line[0] == 'W') writePage(address);
  else Serial.println(F("E command"));
}

void setup() {
  PORTC |= _BV(0);                // WE high before it is an output, so that it never goes low
  DDRC |= _BV(0);
  DDRD |= _BV(2) | _BV(3) | _BV(4);
  listen();
  setAddress(0, true);
  Serial.begin(115200);
  hello();
}

void loop() {
  while (Serial.available() > 0) {
    char c = Serial.read();
    if (c == '\n') {
      line[length] = 0;
      obey();
      length = 0;
    } else if (c != '\r') {
      if (length < sizeof(line) - 1) line[length++] = c;
    }
  }
}
