# SmartShop Milestone 3 demo

**Group 6, CSCN72030**
**Presenter:** Farhiya Ahmed
**Section:** SQLite, admin permissions and alarm logging

## Before presenting

- Follow the [README demo steps](../README.md) on the presentation laptop with a fresh demo database.
- Verify the account signs in and both **Recent sensor events** and **Recent command audit** appear.
- Run the alarm once and watch the smoke detector change. Restart the app with the same database and confirm you can still find the earlier audit entry.

## Live demo and script

| Approx. time | Show | Say |
| --- | --- | --- |
| 0:00–0:25 | Title slide and dashboard | Hi, I’m Farhiya from Group 6. My part covers the smoke detector, the shock sensor, the alarm and SQLite logging. I’ll show what SmartShop records when a sensor changes and when an administrator sends a command. |
| 0:25–1:10 | Sign in. Point to **Smoke detector** and **Recent sensor events**. | This is simulated smoke data. When the smoke reading reaches Warning or Critical, SmartShop writes an event to SQLite. Here we can see the time, reading, and status. |
| 1:10–2:10 | Select **Activate Alarm**. Read the confirmation and match the audit ID to the audit table. Then select **Deactivate Alarm**. | The admin sends a command to activate the alarm. The simulator confirms the new state. This audit row tells us who sent the command and what happened. I’ll deactivate the alarm now. |
| 2:10–2:40 | Point to the two tables. | EventLog records what the sensors reported. AuditTrail records a device command and its outcome. We tested that the records are still there after the app restarts. |

If the smoke alert has moved off the list, wait for the next warning cycle. To demonstrate access permissions, sign out and show that the controls and log tables are hidden. There is no need to show the demo password on screen.

## Questions to practise

- **Why SQLite?** It saves the logs in a local file that the team can use during the demo and open again after a restart.
- **What if someone without permission tries a command?** SmartShop checks the user’s role, rejects the command, and records the attempt when SQLite is available.
- **What if the alarm changes but the audit write fails?** The page still shows the confirmed alarm state and reports that SQLite could not save the audit outcome.
- **How does SmartShop know what to save?** It logs Warning and Critical sensor conditions when the condition changes, records unavailable readings, and saves the outcome of device commands.

See the [integration test report](test-report.md) for the scenarios run on Linux. Complete the in-class usability check using the team’s presentation build.
