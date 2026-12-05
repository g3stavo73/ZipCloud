# ZipCloud brand

The mark is a cyan cloud split by a zipper: cloud infrastructure opened up, measured and under control.

<img src="zipcloud-logo.svg" alt="ZipCloud reference mark" width="160" height="160" />

## Files

| File                                       | Use                                             |
| ------------------------------------------ | ----------------------------------------------- |
| `zipcloud-logo.svg`                        | Primary square logo, README and social previews |
| `../../dashboard/public/favicon.svg`       | Browser favicon                                 |
| `../../dashboard/public/zipcloud-logo.svg` | Console sidebar mark                            |

## Palette

| Token         | Hex       |
| ------------- | --------- |
| Navy          | `#0b3478` |
| Deep navy     | `#041b4d` |
| Cyan          | `#2ee6f6` |
| Ice highlight | `#9bfbff` |
| Ink           | `#062a6b` |

Use the logo on navy or near-black backgrounds. Keep clear space around it equal to the height of the
zipper slider, and do not stretch, recolor or crop the mark.

## Terminal mark

The `zipcloud` CLI renders the same identity in monochrome ASCII. It keeps the
cloud outline, horizontal zipper teeth, right-hand slider and diagonal pull tab.
The standard mark is 12 lines by 46 columns; the compact mark is 8 lines by 24
columns. The terminal mark uses no ANSI color, Unicode drawing characters or
terminal graphics, so it remains recognizable with `NO_COLOR=1`.

```text
              .--.
            .'    '.
          .'  .--.  '.
         /   /    \   \
        /   /      \   \
       /___/________\___\___________
          |=|=|=|=|=|=|=|=|=|=|    [##]
          |=|=|=|=|=|=|=|=|=|=|    [##] \
           - - - - - - - - - -     [##]  \
         .'                              \ \
        /                                 \__\
       /___________________________________\
```
