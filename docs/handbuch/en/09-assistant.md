# Assistant

Describe in a sentence what should happen, and the assistant builds the steps for it. It is off by default and can run entirely on your PC.

## Setting it up on this PC

This way nothing leaves your computer:

1. Install Ollama, a free program that runs AI models on your PC. You get it at `ollama.com`.
2. Open **Settings** in AblaufPilot and choose **On this PC** for the assistant.
3. AblaufPilot suggests a model that fits your graphics card. Click **Download**. It is several gigabytes.

| Model | Size | Fits |
| --- | --- | --- |
| `gemma4:e2b` | 4.6 GB | smaller graphics cards |
| `gemma4:e4b` | 6.6 GB | stronger graphics cards, more accurate |

## With Claude

Claude is an AI service by Anthropic and also understands long, complicated requests. You need an API key or a sign-in through `ant auth login`, and every request costs money. Before anything is sent, AblaufPilot shows exactly the text that goes to Anthropic. Anthropic keeps it for 30 days.

AblaufPilot stores the key encrypted.

## Describing a flow

The assistant is in the designer on the right, behind the sparkle icon. Write what should happen and press Enter.

Requests that name the place, the thing and the goal work well:

```
Take all PDFs from C:\Inbox, put today's date in front
of the name and move them to C:\Archive.
```

The assistant splits the request, builds the steps and checks them. Then you see the proposal. Risky actions such as deleting are marked. **You still have to fix this** lists what it could not know, such as an element on the screen.

![A proposal from the assistant](../../bilder/assistent-en.png)

**Insert** puts the steps into the flow. `Ctrl+Z` takes them back. The assistant never starts anything by itself. It only lets local models overwrite existing files or delete for good if your request says so.

## How good is it?

Measured with 46 tasks on a laptop with 6 GB of graphics memory. "Right" means: a valid flow with the expected actions. Whether every value is right as well was not measured. We knew 30 of the tasks during development, 16 were new.

| Model | Valid | Right | Usual time |
| --- | --- | --- | --- |
| `gemma4:e2b` | 44 of 46 | 37 to 40 of 46 | 3 seconds |
| `gemma4:e4b` | 46 of 46 | 44 to 45 of 46 | 6 seconds |

Single requests took up to 25 seconds. So with the smaller model, up to one request in five goes wrong. Read the proposal before you run it, and split big tasks into several requests.

## Work in small steps

This setting is on, and it is what makes small models useful: AblaufPilot asks them many small questions instead of one big one. Only switch it off for large local models that can take in more at once.

## Having errors explained

When a flow fails, **Explain** appears at the bottom. The assistant receives the message and the action concerned and names the cause and a solution.
