SmartShop Group 6 | Windows x64 desktop launcher

Extract the ZIP. Place SmartShop.Desktop beside SmartShop.Web, or keep
your project in %USERPROFILE%\SmartShop-Final-Test. Close the old server
and any running copy of SmartShop Desktop. Double-click Build-Desktop.cmd.
The first build needs the .NET 10 SDK, NuGet access and free disk space.
WebView2 Runtime is required to open the window. If necessary install it from
https://developer.microsoft.com/microsoft-edge/webview2/ (Evergreen Runtime).

The script runs the solution tests and publishes the web server and WinForms
app into a new folder under %LOCALAPPDATA%\SmartShopGroup6. It copies UI,
Data and Storage, creates or updates the SmartShop Group 6 shortcut, then
opens the app. It leaves the original project source and solution unchanged.
The executable is SmartShop.Desktop.exe. Keep its entire build folder together.
Rebuild after editing the original web app. Older Build-* folders remain.

Check the sign-in screen, buy one product as Customer, sign out, then sign
in as Administrator and check Inventory Management. Restock one unit and
verify the count as Customer. Closing the desktop window stops its own
local server. The simulation starts over on next launch. A separately
running browser server has its own stock. This is a demo using the existing
login and inventory logic. It adds no authentication or persistence.
