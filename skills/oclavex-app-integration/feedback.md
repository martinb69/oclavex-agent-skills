# Ratings and feedback

The app can ask a customer to rate a feature and let them send a problem, an idea or a comment. Both go to
Oclavex signed in with the license's own token: no account, no secret. The vendor reads them in the portal under
**Feedback**, and sets the rating questions under **Feature ratings** (the `oclavex-portal-setup` skill). The
vendor's Oclavex plan must include user ratings (Evaluation, Professional, Flex or Enterprise); otherwise the calls
are refused with `403 license.no_permission`.

The calls are on `Session.Feedback`, shown in `code/dotnet/ConsumerDemo/PlanLicensing.cs`.

## Rate a feature

1. `GetRatingPromptAsync()` returns a result whose value is the question Oclavex wants this customer to answer,
   or null when it has none. The sample wraps it as `GetRatingQuestionAsync()`, which returns the question or null.
   The question comes from the vendor's rating campaign, not from the app, so it can change without a release.
2. Show `question.Question`, take a rating of **1 to 5** and an optional remark.
3. `RateAsync(question, rating, remark)`.

When there is nothing to ask, or Oclavex can't be reached, ask nothing: a question must never turn into an error
for the customer.

## Send feedback

`Session.Feedback.SendFeedbackAsync(kind, title, text, contactEmail)`, with `FeedbackKind.ProblemReport`,
`FeatureRequest` or `GeneralComment`. It returns the stored item, marked New. The sample's own
`SendFeedbackAsync(kind, title, text)` passes no `contactEmail`: add that parameter to the wrapper when the app
sends a reply address.

- Title 1 to 100 characters, text 1 to 5,120. Check before sending.
- Oclavex takes 20 items a day from one activation; show a friendly message when it refuses more.

## The reply address

Oclavex takes the first reply address it has: the signed-in user's email, then `contactEmail`, then the email the
activation was confirmed with, then the email the activation code was sent to, then the **entitlement's contact**. The last two
may be someone other than the person who wrote the item (an IT admin, a buyer).

To let the vendor answer the writer, the app **asks for their email address explicitly**, in the feedback form,
with a short line such as "We'll only use this address to answer your feedback." Leave the field optional and
empty by default, and never fill it from the license, the OS account or another source. Tell the user (the
developer) about this choice when you add the form.
