# ColorDials for LoupixDeck

Color grading dials for [LoupixDeck](https://github.com/RadiatorTwo/LoupixDeck). Works with DaVinci Resolve and Capture One.

ColorDials connects to these applications as a control panel, so a dial changes a control directly instead of moving the mouse. It needs no other program.

Not affiliated with or endorsed by Blackmagic Design, Capture One or Tangent Wave.

## Features

- Dials for Lift, Gamma, Gain, Offset, contrast, pivot, saturation, temperature, tint and the other Primaries controls. Press a dial to reset it.
- Color balance on two dials (X and Y) per wheel.
- Dials for the palette that is open in Resolve, such as Log, Curves or Qualifier, with the names Resolve reports.
- Fine Adjust, acceleration and separate sensitivity settings.
- Live values on the side strips.
- Wheel tiles that show the color and brightness of the Lift, Gamma and Gain wheels, and the color of the Log wheels.
- Dials for zoom, position, rotation, opacity and crop on the Edit page, a frame jog, and timeline markers.
- Buttons for nodes, stills and bypass, and the keys of the open palette.
- Dials and actions for Capture One.

## Requirements

- Windows and LoupixDeck 1.72.0 or later.
- DaVinci Resolve or Capture One.
- Tangent Hub and Nudge must be closed. They use the same connection.

## Setup

**DaVinci Resolve:** set **Preferences > System > Control Panels** to **Tangent Devices Element**, save and restart Resolve.

**Capture One:** turn on **Edit > Preferences > General > Tangent Integration > Enable Tangent device support** and restart Capture One.

For the Edit page, also set **Preferences > System > General > External scripting using** to **Local**. This needs DaVinci Resolve Studio.

The plugin settings show whether each application is connected.

## Use

All commands are in the **ColorDials** group, in one folder for each application:

| DaVinci Resolve | What is in it |
| --- | --- |
| Color Wheels | Lift, Gamma, Gain and Offset: level, color balance, the wheel tiles and a tone curve tile |
| Primaries | Contrast, pivot, saturation, temperature and the other single controls |
| Open Palette | Buttons that open a palette, and Last Palette |
| Palette Buttons | 12 buttons that change with the open palette |
| Palette Dials | 12 dials that change with the open palette |
| Nodes and Stills | Nodes, stills, undo and bypass |
| Edit Page | Clip dials, frame jog, jumping between cuts or markers, and a clip info tile |
| Timeline Markers | One button for each color |
| Clip Markers | The same on the clip, so they move with it |

| Capture One | What is in it |
| --- | --- |
| Exposure and Color | Exposure, contrast, white balance, clarity and similar |
| Color Balance | Master, shadow, midtone and highlight |
| Sharpening, Noise and Grain | Detail controls |
| Layer and Zoom | Layer opacity and viewer zoom |
| Actions | Next photo, crop, copy and apply adjustments, and more |

**Fine Adjust** is directly in the group because it works on every dial.

A layout to start with is one workspace for each application. For Resolve:

1. **Color:** Lift, Gamma, Gain, Offset, Contrast and Pivot on the dials; the three wheel tiles, nodes, Bypass and Fine Adjust on the buttons.
2. **Palette:** Palette Dial 1-6 on the dials and Palette Button 1-12 on the buttons, in order from the top left.
3. **Edit:** Zoom, Position X and Y, Rotation, Opacity and Frame Jog on the dials; markers on the buttons.

**Palette Dial** and **Palette Button** have no fixed function. Resolve decides what they do and sends their names, so they change when you open another palette:

| Open palette | Palette Buttons | Palette Dials |
| --- | --- | --- |
| Power Windows | Circle, Gradient, Add, Linear, On/Off, Delete, Polygon, Track Forward, Next, Curve, Track Back, Previous | Size, Aspect, Pan, Tilt, Rotate and more |
| Others | Whatever the palette offers, with its name on the tile | The same |

A tile that says **Open a palette** is waiting for one. Primary has no palette buttons, because its keys are mostly resets.

Some palettes have more than six dials. **Dials 7-12** on a free palette button, or a tap on the ColorDials strip, switches the first six palette dials to the others and back.

### Build your own workspace

1. Drag an action to a dial. It covers both directions and the press, which resets.
2. For icons and rings beside the dials, set the side strip of the dial page to **Plugin** and choose **ColorDials**. Do this once for each dial page.
3. Drag actions to the touch keys. They bring their own icon, color and name.
4. For palettes, make a page with **Palette Button** 1 to 11 and a dial page with **Palette Dial** 1 to 6. Put a key that goes back on the last place. Then add LoupixDeck's go to page commands to the key that opens a palette.
5. Resolve often shows one palette at a time, and only an open palette has values. Turning a wheel or Primaries dial opens its palette. To see the values before you turn, give the button that goes to your wheels page a second action, **Open Palette > Primary**.

A black tile is not used by the open palette.

The Edit dials change the selected video clip, or the clip under the playhead when nothing is selected. **Clip Info** shows which one, and tells when its track is locked.

**Jump Markers** stops at every timeline marker. Press the dial to pick one color.

## Current limitations

- The dot on a wheel tile is worked out from the RGB values.
- The tone curve tile shows the whole grade of the clip, not only Curves or the current node. Resolve leaves out parts that a LUT cannot hold, such as windows and qualifiers. It needs scripting, like the Edit page.
- Clip markers need a clip without a speed or frame rate change.
- Resolve values are read from the Primaries palette. Color Wheels, Color Bars or Log Wheels must be open. A Log wheel has no brightness value in Resolve, so its dial shows the average of red, green and blue. While Resolve is in the background the last values stay on the dials.
- Resolve can have only one knob bank open, so a control from another bank takes a moment to respond.
- HDR wheels, OFX and single R/G/B channels of Lift, Gamma and Gain are not available.
- Capture One dials work only while Capture One is in front.
- When a Resolve dial shows no value, the LoupixDeck log says which palette the values come from and which are missing.

## Development

See [DEVELOPMENT.md](DEVELOPMENT.md).

## License

See [LICENSE](LICENSE).
