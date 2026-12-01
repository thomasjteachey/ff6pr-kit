"""Generic tests for the 65816 decoder and vanilla FF6 battle-bank tracer."""
import os
import sys
import unittest

HERE = os.path.dirname(os.path.abspath(__file__))
PROJECT = os.path.dirname(os.path.dirname(HERE))
sys.path.insert(0, os.path.join(HERE, "..", "tools"))
import snes_disasm as D  # noqa: E402

US = os.path.join(PROJECT, "rom", "vanilla", "Final Fantasy III (USA).sfc")
JP_ROM = os.path.join(PROJECT, "rom", "vanilla", "Final Fantasy VI (Japan).sfc")
if not os.path.exists(US):
    US = None


@unittest.skipUnless(US, "no US ROM")
class Decoder(unittest.TestCase):
    def test_opcode_table(self):
        self.assertEqual(len(D.OPCODES), 256)
        self.assertEqual(D.OPCODES[0x89], ("BIT", D.IMM_M))
        self.assertEqual(D.OPCODES[0xFC], ("JSR", D.ABSIX))
        self.assertEqual(D.OPCODES[0x5C], ("JML", D.LONG))
        rom = D.Rom(bytes([0xA9, 0x34, 0x12, 0xA2, 0x01, 0x00, 0x80, 0xFE] + [0] * 0x10000), "hirom")
        a8 = D.decode(rom, 0xC00000, m8=True)
        a16 = D.decode(rom, 0xC00000, m8=False)
        self.assertEqual((a8.text, a8.size, a16.text, a16.size), ("LDA #$34", 2, "LDA #$1234", 3))
        self.assertEqual(D.decode(rom, 0xC00003, x8=False).text, "LDX #$0001")
        self.assertEqual(D.decode(rom, 0xC00006).text, "BRA $0006")

    def test_mappers(self):
        r = D.Rom(bytes(0x600000))
        self.assertEqual(r.mapper, "exhirom")
        self.assertEqual(r.offset(0xC21234), 0x021234)
        self.assertEqual(r.offset(0x41EA00), 0x41EA00)
        self.assertEqual(r.offset(0x5F58F0), 0x5F58F0)
        self.assertEqual(r.offset(0x7E0000), None)
        us = D.Rom.load(US)
        self.assertEqual(us.mapper, "hirom")
        self.assertEqual(us.offset(0xC24B5A), 0x024B5A)

@unittest.skipUnless(US and os.path.exists(JP_ROM), "no US/JP ROM")
class Tracer(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        cls.us = D.Rom.load(US)
        cls.jp = D.Rom.load(JP_ROM)
        entries = [0xC20000, 0xC20003, 0xC20006, 0xC20009]   # the battle bank's jump vector
        cls.us_code = D.trace(cls.us, entries, banks=[0xC2])
        cls.jp_code = D.trace(cls.jp, entries, banks=[0xC2])

    def test_battle_bank_clean(self):
        for code in (self.us_code, self.jp_code):
            self.assertEqual(code.conflicts, [])
            self.assertEqual(code.overlaps, [])
            self.assertGreater(len(code.insns), 10000)

    def test_known_routines(self):
        c = self.us_code
        for r in (0xC24B5A, 0xC24781, 0xC24792, 0xC22D71, 0xC226C9):   # random, multiply, divide, monster load, ...
            self.assertIn(r, c.routines, D.snes_str(r))
        self.assertEqual(c.insns[0xC2000C].text, "PHP")
        self.assertIn(0xCF0000, {t.table & 0xFFFF00 for t in c.routines[0xC22D71].tables} |
                      {t.table for r in c.routines.values() for t in r.tables if t.table == 0xCF0000})
        listing = c.listing(0xC24B5A, 0xC24B70)
        self.assertIn("sub_C24B5A:", listing)

    def test_widths_followed(self):
        """C2/2D71 loads the formation's monster data with 16-bit A (REP #$20) and back."""
        c = self.us_code
        self.assertEqual(c.insns[0xC22D78].text, "LDA $CF8400,X")
        self.assertFalse(c.insns[0xC22D78].m8)
        self.assertTrue(c.insns[0xC22D82].m8)

    def test_jp_us_alignment(self):
        """The JP v1.0 battle bank is US code at shifted addresses: `align` pairs them."""
        a = [self.jp_code.insns[k] for k in sorted(self.jp_code.insns)]
        b = [self.us_code.insns[k] for k in sorted(self.us_code.insns)]
        m = D.align(a, b)
        self.assertGreater(len(m), 0.9 * len(a))
        self.assertEqual(m.get(0xC2000C), 0xC2000C)
        inv = {v: k for k, v in m.items()}
        self.assertIn(0xC24B5A, inv)          # US random() has a JP twin
        self.assertEqual(self.jp.read(inv[0xC24B5A], 8), self.us.read(0xC24B5A, 8))


if __name__ == "__main__":
    unittest.main()
