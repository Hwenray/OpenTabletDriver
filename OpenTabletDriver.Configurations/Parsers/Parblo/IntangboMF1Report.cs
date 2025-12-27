using OpenTabletDriver.Plugin.Tablet;
using OpenTabletDriver.Plugin.Tablet.Wheel;

namespace OpenTabletDriver.Configurations.Parsers.Parblo
{
    public struct IntangboMF1Report : IAuxReport, IRelativeWheelReport
    {
        public IntangboMF1Report(byte[] report)
        {
            Raw = report;

            // Prevent XP-Pen parser from misinterpreting wheel-center as AuxButton4
            var aux = new bool[8];
            aux[4] = false;

            // Wheel-center button (Keyboard HID, hidraw0)
            // report[3] = 0xFC (pressed), 0x00 (released)
            aux[0] = (report.Length >= 4 && report[0] == 0x02 && report[3] == 0xFC);

            AuxButtons = aux;

            // Wheel rotation (Vendor HID, hidraw2)
            // report[3] = 0x01 (CW), 0x02 (CCW)
            if (report.Length >= 4 && report[0] == 0x02)
            {
                if (report[3] == 0x01)
                    Delta = 1;
                else if (report[3] == 0x02)
                    Delta = -1;
                else
                    Delta = null;
            }
            else
            {
                Delta = null;
            }
        }

        public bool[] AuxButtons { get; set; }
        public int? Delta { get; set; }
        public byte[] Raw { get; set; }
    }
}
