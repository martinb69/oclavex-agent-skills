# Ratings and feedback

Ratings and feedback need a tenant plan with user ratings (Evaluation, Professional, Flex or Enterprise; not Basic).
The app sends them with the license's own token, so customers need no account.

## Rating campaigns

**Grow → Feature ratings** holds the campaigns the app's questions come from.

1. Create a campaign and add a question per feature you want rated, each with a **priority**.
2. Oclavex asks each customer about one feature at a time: the one with the lowest priority number among the
   features on their plan that they haven't answered yet. A feature not on their plan is never asked about.
3. A campaign can be limited to an offer and given an end date. With neither, it asks every customer who has the
   features.
4. A changed question or priority reaches the app at once, with no new release.

When Oclavex has nothing to ask, the app asks nothing.

## Reading what customers sent

- **Grow → Feedback**: problem reports, feature requests and comments on the first tab, ratings on the **Ratings**
  tab.
- A customer can send 20 items a day from one activation. Titles take up to 100 characters, texts up to 5,120.
- **Reply address.** Oclavex takes the first address it has: the signed-in user's email, then the address the app
  sends, then the email the activation was confirmed with, then the **entitlement's contact**. The entitlement's
  contact may be someone other than the person who wrote the item. If the operator wants to answer the writer, the
  app has to ask the writer for their address (the developer's skill does that).
