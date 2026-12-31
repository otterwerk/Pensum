# Connect to Azure DevOps

Pensum works with Azure DevOps in the cloud (dev.azure.com). It changes nothing there unless you allow it.

## Make a token

1. In Azure DevOps, open **User settings** (next to your picture), then **Personal access tokens**.
2. **New Token**, for one organization. Choose **Custom defined** and tick:
   - **Work Items**: Read, or **Read & write** if Pensum may change items
   - **Code**: Read, for reviews and what is said about your pull requests
   - **Project and Team**: Read
   - **Build**: Read for failed builds, or **Read & execute** if you want to approve from Pensum
   - **Identity**: Read, so approvals and reviews for your groups are found
3. Copy the token.

## Connect

In Pensum's settings, under **Sources**, press **Connect** on the Azure DevOps card, enter your organization and paste the token. You can also enter the date the token expires, and
Pensum tells you a week before.

The token is kept in the password store of your computer (the Credential Manager on Windows, the keyring on Linux), never in a file. Other Otterwerk apps on the same computer can offer to use it, and Pensum offers theirs where you connect. Each app keeps its own copy, so disconnecting one leaves the others as they are. It is only sent to dev.azure.com, and to vssps.dev.azure.com to ask which groups you are in.

The Azure DevOps card lists each right as **Allowed** or **Missing**; press **Check again** after you changed the token.
Without a right, only the part that needs it stops working, and Pensum says which one is missing. Rights to change
things can't be tried without changing something, so those show up the first time you use them.

## Your lists

"My assigned items" and "Reviews for me" are there from the start. For another list, choose **Add a list** in the backlog
(the Azure DevOps card in the settings has the same button) and pick a query from the tree, or open the query in Azure DevOps, copy the address from your browser and paste it there.
Shared queries and your own both work. A query that speaks
of the current iteration may need a team, which Pensum can't take from the address yet.

Pensum reads again when it starts and every five minutes.

## Reviews

A review shows how many files there are to read, in how many folders, the open comments and the work items it belongs to.
Files that are only renamed, and lock or generated files, are not counted. Its hours are guessed from that: 15 minutes
for up to 3 files, half an hour up to 10, one hour up to 25, two up to 50, and three beyond. Your own hours win.

## Needs you

On top of your day and your backlog, Pensum lists what waits for you:

- builds you started that failed, until a newer run of that pipeline and branch succeeds,
- pipeline approvals for you or one of your groups,
- votes and open comments on your own pull requests.

Press **+ My day** to plan one of them. A new approval also asks in the corner of the window, where you can approve or
reject it. Both ask a second time, because neither can be taken back. Under **What Pensum picks up** on the Azure DevOps
card you can switch each kind off.

![An approval asks in the corner of the window](images/approval-light.png)

## Changes in Azure

Approving is separate: it happens only when you press it and confirm.

Press **Manage** on the Azure DevOps card and switch **Changes in Azure** to *Allowed*. It is off until you do. Try it on a test project first.

| When | What happens in Azure |
|---|---|
| A free item enters your day | It is assigned to you, after a check that nobody took it in the meantime |
| That item leaves your day again | Your name is removed, but only if Pensum had put it there |
| You take over a colleague's item | It is assigned to you |
| You press one of your buttons | What you set for it: a new state, a comment, a tag, or who has it next |

Start with the set for **Testing** or **Development** and change it. State names differ between projects. If Azure refuses
a change, Pensum shows what Azure said and leaves the item as it was.

## Hours

Pensum takes an item's hours from *Remaining Work*, or else *Original Estimate*. If a board keeps them in another field,
choose it for that project on the Azure DevOps card.

![Connected: your lists and where each board keeps its hours](images/connected-light.png)
