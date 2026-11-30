# PreySense v3.1.5 (PHN16-73 fork)

First release of the PHN16-73 fork ([kaiizu/PreySense](https://github.com/kaiizu/PreySense)), based on upstream v3.1.4.

- **Changed** the keyboard backlight idle timeout to the firmware's own mechanism, the EC HID command Acer's services use. The timeout keeps working with PreySense closed, and only the built-in keyboard wakes the backlight.
- **Added** a monitor selector for refresh rate. With an external display connected, choose the built-in screen or a monitor. Auto refresh rate only ever changes the built-in screen.
- **Added** a *Keep this refresh rate?* prompt that reverts after 15 seconds, like Windows display settings.
- **Fixed** arrow keys and type-ahead switching display modes through the refresh-rate dropdown.
- **Fixed** refresh-rate changes landing on an external primary monitor instead of the laptop screen.
- **Changed** the GPU mode tiles to Auto, iGPU, dGPU and MUX, with tooltips explaining each mode. The active mode is always highlighted, and the Display header shows which GPU drives the selected screen.
- **Added** AMOLED, Nord, Tokyo Night, Dracula, Catppuccin and Cyberpunk themes, each with its own accent. Dark now uses softer system grays.
- **Changed** icons to Material Symbols Rounded (embedded) and refreshed the app artwork.
- **Improved** layout, tooltips and translations. Spanish *Configuración* and *Ajuste fino* no longer collide, and *Lighting Settings* is translated in every language.
- **Changed** update checks to use this fork's releases.
