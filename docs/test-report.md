# SmartShop M3 integration test report

Group 6 · CSCN72030 · December 4, 2026

## Test setup

The integration branch was tested on Linux with the .NET 10 SDK, the SmartShop web app, the repository's simulated device feeds, and a fresh local SQLite database. The app was restarted with the same database to check that records persisted.

| Check | Observed result |
| --- | --- |
| Solution build | Passed with zero warnings and zero errors. |
| Automated test suite | 223 passed, zero failed, and zero skipped. The suite includes the checkout and kiosk integration tests. |
| Dashboard | The app returned seven available sensors and five available actuators with distinct IDs. |
| Admin login and role permissions | A valid admin account could sign in. An incorrect password was rejected. Staff and signed-out users were denied device commands and could not read the logs. Signing out removed log access. |
| Device commands | The alarm confirmed Active and Inactive. Lighting confirmed Off, ventilation confirmed Boost, the entrance lock confirmed Locked, and the checkout station confirmed Closed. The alarm rejected an invalid state. |
| Command audit | The database stored six confirmed and three rejected commands, with the actors and outcomes recorded. Rejections covered signed-out access, staff access, and an invalid device state. |
| Sensor events | The smoke detector's Warning and Critical readings appeared in SQLite. Removing its simulation file from a temporary build logged an unavailable reading with a null value. The file was restored after the check. |
| Kiosk purchase | An unknown item left shelf stock unchanged. Purchasing one `MILK-1L` reduced stock by one and wrote an event to SQLite. |
| Audit write failure | The alarm confirmed Active when an intentionally blocked SQLite audit update failed. The page displayed the confirmed state and reported the write error separately. The incomplete audit record retained an unset outcome. |
| Persistence | The admin account, command audit and purchase event were still available after restarting the app. |

## Reproduce the checks

1. Run `dotnet build SmartShop.slnx` and `dotnet test SmartShop.slnx` from the repository root.
2. Follow the SmartShop demo steps in the [README](../README.md) with a fresh SQLite file.
3. Sign in as the demo admin, issue an alarm command, and check the audit entry on the dashboard.
4. Watch for a smoke detector event and simulate a kiosk purchase. Check the event log for both entries.
5. In a disposable build, temporarily rename the copied `Data/smoke_detector.txt` file under the admin app's build output. Confirm an unavailable smoke reading is logged. Restore the file and confirm that live readings resume.

The running app checks covered the simulated devices, login, and SQLite through the web app's HTTP endpoints. The team's in-class usability test, presentation-laptop verification and final submission are pending.
