# SmartShop database demo

**Farhiya Ahmed, Group 6, CSCN72030**

Take about one minute. Before you start, open SmartShop and sign in as the demo administrator. Wait for a smoke warning to appear under **Recent sensor events**.

| Do this | Say this |
| --- | --- |
| Open the dashboard. | Hi, I’m Farhiya from Group 6. I’ll show two things SmartShop saves in SQLite. |
| Point to a smoke warning under **Recent sensor events**. | This is a smoke warning. SmartShop saved it in the database. |
| Click **Activate Alarm**. Match the saved audit ID in the message to the row under **Recent command audit**. | The alarm turned on. This row shows that SmartShop saved my command. |
| Click **Deactivate Alarm**. | That’s how SmartShop keeps a record of what happened. |

If asked where the records go, say “Sensor warnings go into `EventLog`. Alarm commands go into `AuditTrail`.”

[Start the dashboard](../README.md#run-the-integrated-smartshop-demo) · [Test report](test-report.md)
