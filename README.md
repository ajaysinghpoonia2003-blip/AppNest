# AppNest 1.3 for Windows 11

AppNest puts movable glass drawers on your desktop. Each collection has its own name, shortcuts, appearance, icon size and layout. This portable x64 build uses the Windows .NET Framework 4.8 runtime and runs as your current user.

## Download & Start

1. Download **AppNest-1.3-Windows11.zip** (or standalone **AppNest-1.3.exe**) from the [GitHub Releases](https://github.com/ajaysinghpoonia2003-blip/AppNest/releases) page.
2. If an older copy is open, select **Quit AppNest** from the tray or the drawer's **… → Quit AppNest**. Launching a second copy brings the running version forward.
3. If you downloaded the ZIP, extract it first, then open **AppNest-1.3.exe**. No setup or administrator access is required.
4. A new user starts with **Favorites**. Click a desktop tile to expand the drawer out of it; click outside, press **Esc**, or launch an app to minimize smoothly back into the tile. Earlier light and dark themes map to White and Midnight, and the liquid glass finish is enabled by default.

## Resize a drawer

Hover over any corner of an open collection until the diagonal handle appears. Drag the corner to resize the drawer and its icons smoothly together while holding the opposite corner steady. A small readout shows the new dimensions and icon size. Release to save the sizes for that collection, or press **Esc** while dragging to cancel.

To change only icon size, hold **Ctrl** and turn the mouse wheel over the open drawer. To return from a custom height to automatic rows, open **… → Size & layout** and click **+** beside **Drawer rows** once.

## Find apps

- Choose **Add** or press **Ctrl+F**. The list scrolls continuously with the wheel or scrollbar. Click a letter to jump to the first matching app. The **#** button groups names that begin with other characters. Dimmed letters have no matches.
- Search by name, several words in any order, or initials such as **vsc** for Visual Studio Code. Use the arrow keys or Page Up and Page Down to select a result, then **Enter** to add or remove it. Click **×** or press **Esc** to clear a query.
- Click the plus sign to add an app, or click its check mark to remove it. Finish with **Done**.

## Build your collections

- Click the collection name at the top of any drawer to switch drawers or choose **New collection**. Pick **Productivity**, **Gaming**, **Editing**, or type any name. A new drawer starts empty and gets its own desktop tile.
- To rename a collection, press **F2** with the drawer open or choose **… → Rename collection**.
- Click **Add → Files** to pick local documents, apps or shortcuts. You can also drop multiple files and local folders directly onto the desktop tile or open drawer.
- Click an icon once to open it. Documents use the Windows file association. Only add files, programs and shortcuts you trust.
- Drag icons to rearrange them. Right-click an icon to rename its label, remove it or move it to an existing or new collection. An item can appear in multiple collections if you add it separately to each one.
- AppNest saves references to the original locations. Removing a shortcut or deleting a collection leaves those originals in place. If a target moves, add its new location.

## Adjust the look

Click **…** in the drawer header to open the compact Settings overlay (**General**, **Appearance**, and **Size & layout**).

In **Appearance**, pick Grey, Black, White, Midnight, Violet or Jade, toggle **Liquid glass** (frosted translucent glass squircles with crystal glyphs) or **Original** (the app's usual artwork), and cycle shared **Wallpaper blur**. Changes update the live drawer behind the menu immediately.

In **Size & layout**, adjust any of the following.

| Setting | Available range |
| --- | --- |
| Icon size | 32 to 96 |
| Drawer width | 320 to 980 |
| Drawer height | Drag from 180 to 1,200, limited by screen space |
| Drawer rows | Auto, one to six, or Custom after a drag |
| Desktop tile | 60 to 132 |

Sizes are in Windows display-independent pixels. AppNest scales the artwork for your monitor and preserves its aspect ratio. Low-resolution source artwork can still look soft. The drawer stays inside the screen's work area and scrolls when needed. Auto fits up to four rows. **Reset sizes** applies only to the selected collection.

Drag a closed tile to reposition it. **Ctrl+N** creates a collection, **Ctrl+F** opens app search, **Ctrl+O** browses for files, and **Esc** closes a panel or returns to the drawer.

## Glass and desktop behavior

Wallpaper blur and **Keep tiles on top** are shared across collections. Glass uses a blurred copy of the desktop wallpaper in memory. Open windows are never captured. A gradient replaces unavailable wallpaper. Alignment is optimized for Windows Fill mode. Other wallpaper layouts and mixed-monitor backgrounds may differ.

Click the four-square AppNest tray icon to restore hidden tiles. Right-click it to refresh glass after a wallpaper change or to quit. AppNest uses floating windows, so other windows or Show Desktop can hide them.

## Memory use

AppNest 1.3 uses software rendering for the glass windows. The installed app list reuses up to 12 rows, loads small previews as you scroll, and clears the preview cache when you leave. Drawer icons use larger artwork and are redrawn at the monitor's scale after a resize. Actual RAM use varies with the number of collections, shortcuts and your display settings.

## Data and source

The layout is stored in %LOCALAPPDATA%\AppNest\folders.json with a backup. To start over, quit AppNest and move the settings directory to a backup location. To remove the app, quit it and delete its downloaded files. This unsigned build has no startup registration, installer or telemetry. Windows policies may restrict packaged app activation.

The repository and portable ZIP include the C# and WPF source. From the `Source` directory in PowerShell, run `.\build.ps1` to compile `build\AppNest.exe`. The script uses the .NET Framework 4.8 compiler and requires no NuGet packages. Run `.\build.ps1 -Test` in an interactive Windows session to launch the checks using temporary layouts and a small test program. Keep the test panel in focus during the UI checks.

To build an MSIX package for Microsoft Store submission from `Source`:

```powershell
.\build.ps1 -Msix -IdentityName "<PartnerCenter.IdentityName>" -Publisher "CN=<PartnerCenter-GUID>" -PublisherDisplayName "<Your Publisher Name>"
```

This generates Store logo assets, builds `resources.pri`, and creates an unsigned Store-ready `build\AppNest-<version>-x64.msix` package (Microsoft Partner Center signs the package automatically during Store certification). Local privacy details for Store submissions live in [PRIVACY.md](PRIVACY.md).

