# ColorDials for LoupixDeck

Color grading dials for [LoupixDeck](https://github.com/RadiatorTwo/LoupixDeck). Works with DaVinci Resolve and Capture One.

ColorDials connects to these applications as a control panel, so a dial changes a control directly instead of moving the mouse. It needs no other program.

Not affiliated with or endorsed by Blackmagic Design, Capture One or Tangent Wave.

## Features

- Dials for Lift, Gamma, Gain, Offset, contrast, pivot, saturation, temperature, tint and the other Primaries controls. Press a dial to reset it.
- Color balance on two dials (X and Y) per wheel.
- Knobs 1-12 for the palette that is open in Resolve, such as Log, Curves or Qualifier, with the names Resolve reports.
- Bank dials: six dials that switch between sets of controls.
- Fine Adjust, acceleration and separate sensitivity settings.
- Live values on the side strips.
- Buttons for nodes, stills and bypass, and default Resolve shortcuts for editing.
- Dials and actions for Capture One.

## Requirements

- Windows and LoupixDeck 1.72.0 or later.
- DaVinci Resolve or Capture One.
- Tangent Hub and Nudge must be closed. They use the same connection.

## Setup

**DaVinci Resolve:** set **Preferences > System > Control Panels** to **Tangent Devices Element**, save and restart Resolve.

**Capture One:** turn on **Edit > Preferences > General > Tangent Integration > Enable Tangent device support** and restart Capture One.

The plugin settings show whether each application is connected.

## Use

Put any dial from **ColorDials - Color** on a dial. To get everything on one page, assign **Bank Dial 1** to **6** and add **Next Bank** to a button. Buttons such as **Curves** open that palette in Resolve and show its first six knobs on the bank dials.

## Current limitations

- Resolve values are read from the Primaries palette. Color Wheels or Color Bars must be open. While Resolve is in the background the last values stay on the dials.
- Resolve can have only one knob bank open, so a control from another bank takes a moment to respond.
- HDR wheels, OFX and single R/G/B channels of Lift, Gamma and Gain are not available.
- Capture One dials work only while Capture One is in front.
- The editing shortcuts use Resolve's default keyboard layout.

## Development

See [DEVELOPMENT.md](DEVELOPMENT.md).

## License

See [LICENSE](LICENSE).
