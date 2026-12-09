# WALeg Legislative Desk

## First run on Windows

1. Extract the entire ZIP to a new writable folder. Keep your existing settings file and bill archive. Launch **WALeg-Desktop.cmd** for the standalone x64 app. No SQL server is needed.
2. Select your legislative year and search set. To reuse an existing profile, click **Select settings…** and choose your prior JSON. If it contains unscoped notes or watch and ignore lists, the desktop asks which biennium owns them and makes a backup before saving. Separate mixed historical records manually. Use a copy if you will keep running an older release.
3. Choose **Sync all bills** to refresh documents and activity. **Refresh activity** just checks legislative status, upcoming meetings and amendment listings. Look for stale indicators and retrieval issues. A local search uses the most recently saved data.
4. Select **Full archive**, then **All sets** and **Search bills** for a combined review. The dashboard counts reflect the returned results. Click a count to filter and **All** to return. The top row scrolls horizontally. For a first baseline open **Alerts** and acknowledge the displayed updates. This does not mark the bills reviewed.
5. Select a bill. **Action center** lets you assign it, choose a meeting, save an ICS reminder or reach official participation pages. Verify the meeting, bill version, committee and deadline before submitting. The links open the Legislature's sign-in portal or directory. No position, comment or testimony is sent automatically.

## Daily review

- **Due today**, **Hearings 48h**, **Written open** and **Executive** separate time-sensitive opportunities. The normal online sign-in cutoff is one hour before a public meeting. Written testimony generally closes 24 hours after it starts. Check the official listing for exceptions. Calendar reminders are two hours before the meeting and are static. Re-export after a reschedule.
- **New** means not yet acknowledged in this set and biennium. **Introduced 7d** uses the feed date. Status and passage filters use the latest available action and may miss intermediate actions. **Legislative history** loads the chronological record, sponsors and recorded votes for a selected bill. Verify exact motions and effective dates there.
- The **Amendments** filter uses published amendment listings. Compare archived versions and review highlighted wording. The change summary flags keywords in changed lines for human review. Agenda descriptions may mention proposed substitutes before a separate document is available. Check **Committee documents** for working drafts. TVW opens a search.
- Use **Alerts & calendar** to enter your district, official session start and cutoff notes. Days are calendar days since the entered start. Cutoffs are entered manually. Notification checks are off by default. When enabled, leave WALeg running, optionally minimized to the tray. It checks about every 30 minutes. Immediate alerts appear on detection. Daily and weekly digests use the next eligible running check. Closing the app stops monitoring. Background checks never trigger paid scoring.
- Watch and permanent ignore lists follow the selected set and biennium. Notes are shared between sets within a biennium. Right-click to mute a version or until the marked text changes after whitespace normalization. These two temporary modes are desktop-local. Use **Include ignored bills**, search again, then right-click to restore. In combined searches a match in an unblocked set can still be displayed. Classification and scoring use the selected set.

## Search and analysis

Use uppercase operators in **Advanced**. Examples include `property AND tax`, `fee OR assessment`, `sheriff NOT retirement`, `regulat*`, `parent NEAR/10 consent`, `"local government" AND 42.56`. AND binds before OR. An expression replaces the normal term requirement. Added and deleted filters inspect HTML markup. Sponsor and committee filters use cached names, status, agenda text and loaded sponsor records. Refresh first. Use **Reset filters** and search again to clear a query.

Attention is the significance of a change. Urgency uses the next known participation deadline or assigned due date. Zero means no upcoming deadline was found. Confidence is the model's judgment of the evidence. Check the **Analysis** tab for expandable findings and quote lookup. Markup is supplied as [ADDED: …] and [DELETED: …] when identifiable. Verify against the official document. Previous plain-text scores remain stored separately. A new assessment costs money. The desktop estimates standard Luna spending for completed requests with usage data and warns before estimated requests over $0.10. This is not an account balance.

## Teams and voting

**Legislators & votes** refreshes the directory and committee assignments, then loads sponsor and roll-call records for watched numbers across sets. Search by district or name. The saved report covers loaded records and counts recorded final passage motions, including repeat votes. Other and excused votes are separate. A missing record does not prove an absence.

Use **Team & sets** to exchange assignments, public notes or a standalone search set. Incoming team files replace matching shared fields after confirmation. Private review notes stay local. Public HTML reports omit original shared notes unless selected. **Export results** defaults to the whole search and offers a visible-only option. **Export notes only** includes archived bills with shared or public notes, even if ignored. Both include saved AI reviews matching the version, model and prompt. You can turn off AI details in the results export. Review files before distributing. Back up both the settings file and the Bills directory. The civic.sqlite3 database holds review history, private fields, alerts, monitoring settings and cached activity. It is not encrypted.

The new dashboard, monitoring, voting, assignments and advanced controls are in the WPF app. The optional CLI and local browser retain a smaller feature set. Both support executive sessions. Use the desktop to migrate old profiles before using them across biennia.
