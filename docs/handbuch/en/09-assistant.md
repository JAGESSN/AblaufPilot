# Assistant

The assistant answers questions about the program, builds flows from a description and changes existing ones. You open it on any page with **Assistant** at the bottom left or with `Ctrl+I`. In the designer it is on the right, behind the sparkle icon.

The AI in it is off by default. It runs on your PC, at a provider of your choice or at an address of your own. Without it, the same field shows you the matching places in the manual.

## Setting it up on this PC

This way nothing leaves your computer:

1. Install Ollama, a free program that runs AI models on your PC. You get it at `ollama.com`.
2. Open **Settings** in AblaufPilot and choose **On this PC** for the assistant.
3. AblaufPilot suggests a model that fits your graphics card. Click **Download**. It is several gigabytes.

| Model | Size | Fits |
| --- | --- | --- |
| `gemma4:e4b` | 6.6 GB | graphics cards with 6 GB or more, recommended |
| `gemma4:e2b` | 4.6 GB | smaller graphics cards. Good for questions, mostly too weak for flows |

## With Claude

Claude is an AI service by Anthropic and also understands long, complicated requests. Choose **Provider** for the assistant and then **Claude (Anthropic)**. You need an API key or a sign-in through `ant auth login`, and every request costs money. Before anything is sent, AblaufPilot shows exactly the text that goes to Anthropic. Anthropic keeps it for 30 days.

AblaufPilot stores the key encrypted.

## With other providers

You can also choose OpenAI, Google Gemini, OpenRouter, NVIDIA NIM, Mistral, Groq, DeepSeek, xAI, Together AI, Fireworks AI, Cerebras, Hugging Face and Cohere.

1. In the **Settings**, choose **Provider** for the assistant and select the service.
2. Click **Add** and paste your API key. If you have none, **Create a key in the browser** leads to the right page.
3. Choose a model. The list comes from the provider. Type a part of the name to narrow it down.

AblaufPilot remembers the key and the model for each provider, so you can switch at any time. Before anything is sent you see the text, the provider and the model.

- **Costs:** depending on the model and your account, usage costs money. The provider lists the prices.
- **Privacy:** what the provider does with your text is explained behind **Privacy and terms**.
- **OpenRouter** passes your text on to the operator of the model. Some store it. You control in your OpenRouter account which operators are allowed.

> [!TIP]
> For flows, use a large, recent model. Small models get everything at once here and often cannot cope with it.

> [!NOTE]
> OpenRouter and NVIDIA NIM were checked with real requests. The others in this section were built from their documentation and tested with a simulated server.

## Own address

Enter any service here that offers the interface of OpenAI, for example LM Studio, vLLM, Azure OpenAI or a server in your company.

- The **address** goes up to and including `/v1`, for example `http://localhost:1234/v1`. With Azure OpenAI it ends in `/openai/v1`.
- An **API key** is only needed if the service asks for one. It counts for this server only. Without `https`, AblaufPilot only sends it to your own PC.
- For small models, switch on **Work in small steps**.
- For Ollama, rather use **On this PC**. The same model answers much faster there.

If the address is on your PC (`localhost`), the text is not shown before it is sent. AblaufPilot does not know whether the program there passes the text on.

## Asking questions

Write your question and press Enter, for example "How do I create a schedule?". You can ask follow-up questions, and in the designer the assistant knows which action is selected.

![An answer with its place in the manual](../../bilder/frage-en.png)

It only answers from this manual. The place is shown below the answer, and a click opens it. If it finds nothing that fits, it says so instead of guessing.

If a [tour](01-first-steps.md#tours) fits your question, **Show me** appears below it. It leads you through the program step by step, even when the AI is off.

At the bottom of the field you see whether it takes your text as a **Question**, as **Build a flow** or as **Change flow**. A click changes it. The conversation ends when you quit AblaufPilot.

## Describing a flow

Write into the same field what should happen.

Requests that name the place, the thing and the goal work well:

```
Take all PDFs from C:\Inbox, put today's date in front
of the name and move them to C:\Archive.
```

The assistant splits the request, builds the steps and checks them. Then you see the proposal. Risky actions such as deleting are marked. **You still have to fix this** lists what it could not know, such as an element on the screen.

**Insert** puts the steps into the flow. If none is open, the assistant creates a new one. `Ctrl+Z` takes them back. The assistant never starts anything by itself. It only lets local models overwrite existing files or delete for good if your request says so.

If you name a CSV file on your PC, AblaufPilot reads its first line for local models. That way the assistant knows the columns. This line is not sent to a provider on the internet.

![A proposal from the assistant](../../bilder/assistent-en.png)

## Changing a flow

Open the flow and write what should be different:

```
Only copy files that are larger than 1 MB.
At the end, show how many there were.
Delete step 4.
```

Write one request after the other. The assistant first shows you what changes: new steps with a plus, removed ones crossed out, and for changed values the old and the new one. Only **Apply** changes the flow, and `Ctrl+Z` takes it back.

- The safest way to name a step is its number. "This step" means the selected one.
- You can keep changing a proposal that you have not applied yet with your next request.
- If you have changed the flow yourself in the meantime, the proposal no longer fits. Then you see **Ask again**.
- After a failed run, "Fix the error" is enough. The assistant receives the message with it.
- It always changes the part of the flow that you are looking at.

The assistant does not get to see what is in password fields. So do not write passwords into other fields, like the text to type, but use credentials for them.

## Having errors explained

When a flow fails, **Explain** appears at the bottom. The assistant receives the message and the settings of the action concerned and names the cause and a solution. Here it also uses what the model knows about Windows, because not every cause is in the manual.

## How good is it?

**Questions:** Measured on a laptop with 6 GB of graphics memory, `gemma4:e4b` with 59 questions, 12 of them without an answer in the manual, `gemma4:e2b` with an earlier version and 60 questions. "Right" means: it names the right place. We did not rate the wording of every answer. We improved the search and the manual with these questions, so new ones hit a little less often: of 14 questions that were new at their first run, the models got 11 and 12 right.

| Model | Right | Admits that the manual says nothing | Usual time |
| --- | --- | --- | --- |
| `gemma4:e2b` | 41 of 47 | 13 of 13 | 1 second |
| `gemma4:e4b` | 45 of 47 | 11 of 12 | 2 seconds |

The first question takes longer because Ollama has to load the model. Even an answer with the right place can be inaccurate. When it matters, read it there.

**New flows:** Measured on the same laptop, `gemma4:e4b` with 58 tasks, `gemma4:e2b` earlier with 54 of them. "Right" means: a valid flow with the expected actions and no invented ones. Whether every value is right as well was not measured. We improved the assistant with these tasks, so new requests succeed a little less often.

| Model | Valid | Right | Usual time |
| --- | --- | --- | --- |
| `gemma4:e4b` | 58 of 58 | 57 of 58 | 5 seconds |
| `gemma4:e2b` | 49 of 54 | 43 of 54 | 2 seconds |

**Changes:** `gemma4:e4b` got 64 of 68 changes right, usually in 3 seconds. We improved it with these as well. Of ten requests that were new at their first run, 7 succeeded. `gemma4:e2b` managed 37 of 58, so changing flows with it is hardly worth it.

**At a provider:** with `qwen/qwen4-35b-a3b` at NVIDIA NIM, 46 of 58 new flows and 65 of 68 changes were right, usually in 17 and 4 seconds. Some of the other flows only had an extra message in them. Other models perform differently.

So read the proposal before you apply it, and try the flow with unimportant files first. Split big tasks into several requests.

## Work in small steps

With Ollama this setting is on, with an address of your own it is off. It is what makes small models useful: AblaufPilot asks them many small questions instead of one big one. Only switch it off for large local models that can take in more at once.
