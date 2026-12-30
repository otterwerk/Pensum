# Connect to Azure DevOps

Pensum works with Azure DevOps in the cloud (dev.azure.com). It only reads. Nothing you do in Pensum changes anything there.

## Make a token

1. In Azure DevOps, open **User settings** (next to your picture), then **Personal access tokens**.
2. **New Token**, for one organization. Choose **Custom defined** and tick:
   - **Work Items**: Read
   - **Code**: Read, for the reviews that wait for you
   - **Project and Team**: Read
3. Copy the token.

## Connect

In Pensum's settings, enter your organization and paste the token. You can also enter the date the token expires, and
Pensum tells you a week before.

The token is kept in the password store of your computer (the Credential Manager on Windows, the keyring through
`secret-tool` on Linux), never in a file. It is only sent to dev.azure.com.

## Your lists

"My assigned items" and "Reviews for me" are there from the start. For another list, open a query in Azure DevOps, copy
the address from your browser and paste it under **Your lists**. Shared queries and your own both work. A query that speaks
of the current iteration may need a team, which Pensum can't take from the address yet.

Pensum reads again when it starts and every five minutes.

## Hours

Pensum takes an item's hours from *Remaining Work*, or else *Original Estimate*. If a board keeps them in another field,
choose it for that project in the settings.

![Connected: your lists and where each board keeps its hours](images/connected-light.png)
