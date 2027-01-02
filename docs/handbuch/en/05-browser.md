# Browser

AblaufPilot controls the Edge or Chrome installed on your PC. You don't need an extension.

## How a web flow begins

1. [Launch browser](aktionen.md#launch-browser) with the address of the page.
2. Then actions such as [Click element on web page](aktionen.md#click-element-on-web-page) and [Populate text field on web page](aktionen.md#populate-text-field-on-web-page).
3. At the end, if you like, [Close web browser](aktionen.md#close-web-browser).

Or you [record the steps](04-ui-elements.md#recording).

## Its own profile

The browser starts with a profile of its own, separate from your usual one. Bookmarks and sign-ins from there are missing. Sign in once in the window that opens. The sign-in then stays for later runs until the website ends it.

The browser stays open after the run. With [Attach to running browser](aktionen.md#attach-to-running-browser) the next run continues there. This only works with windows that AblaufPilot has started. If the flow already has a browser of its own, the action looks there first, also in an invisible one.

When a click opens a new tab, the same action connects you to it. If several tabs match the title or URL, it takes the first. Set "If several match" to **Only take a newly opened one, the last** if tabs should not count that the flow has already used or that were open before.

> [!NOTE]
> "Invisible (headless)" uses an empty profile every time. Pages that need a sign-in then need it inside the flow.

## Questions of the page

Some pages ask "Are you sure?" before they delete or send something. Unless you set it otherwise, AblaufPilot declines such questions. Choose **Confirm** under "Questions of the page" in [Launch browser](aktionen.md#launch-browser) if the flow should accept them. This then applies to all questions in this browser, also after [Attach to running browser](aktionen.md#attach-to-running-browser). The setting there is "As before", and only another choice changes it. While recording, it is set for you.

## Reading data

- [Get details of element on web page](aktionen.md#get-details-of-element-on-web-page) reads a single text, value or link.
- [Extract data from web page](aktionen.md#extract-data-from-web-page) reads a whole table or list.

For a table, just point at it. AblaufPilot recognises the columns by itself. For repeating entries such as search results, say what you need, one column per line:

```
Title=h2
Price=.price
Link=a@href
```

What follows the `@` is an attribute instead of the visible text. If there is a "Next page" button, enter its selector and AblaufPilot turns the pages by itself.

Some pages keep rows that they do not show, for example after filtering. With "Leave out hidden rows" AblaufPilot only reads what can be seen.

## Files

[Click download link on web page](aktionen.md#click-download-link-on-web-page) waits until the file is complete and puts it into your folder. A file of the same name there is overwritten. With "Use a new name" it stays, and the download is called `Invoice (2).pdf`, for example. [Upload file to web page](aktionen.md#upload-file-to-web-page) hands over a file without a file dialog. [Save web page as PDF](aktionen.md#save-web-page-as-pdf) turns the page into a PDF.

## When something is not found

- Does the page load more content later? Put [Wait for web page content](aktionen.md#wait-for-web-page-content) before the action.
- Does the selector look like `div:nth-of-type(3)`? Then it depends on the order. Pick the element again or write a fixed name such as `button:text-is("Next")`.
- For difficult pages there is [Run JavaScript function on web page](aktionen.md#run-javascript-function-on-web-page).

## Web services instead of web pages

If a service offers a web interface for programs, [Invoke web service](aktionen.md#invoke-web-service) is faster and more stable than any click. [Convert JSON to object](aktionen.md#convert-json-to-object) makes the answer readable. [Download from web](aktionen.md#download-from-web) fetches a file without a browser.
