# AI policy

## How Zinc is made

AI is a big part of how I build Zinc. I design each feature, decide how it should work, and review, test, and refine the changes before they ship. When an agent makes a meaningful contribution, I include an `AI disclosure:` line in my commit message. I write my own replies to issues, discussions, and pull requests.

## Contributing with AI

You're welcome to use AI for code and text. You're responsible for what you submit, including the parts an agent wrote. If you're using a coding agent, see [AGENTS.md](AGENTS.md) for the project instructions.

### Say when you used AI

If AI wrote or substantially shaped any part of an issue, pull request, or comment, name the tool and say roughly how much it did. A sentence is enough.

> Claude Code wrote the first draft of the parser. I rewrote the error handling.

Include that sentence in the issue or comment itself. Pull requests have an **AI disclosure** section. Simple autocomplete, spellchecking, and asking a chatbot a question don't need a disclosure.

### Review and test your changes

You should be able to explain what changed and why without asking the agent. This matters especially around libghostty, ConPTY, and the renderer, where a change that looks right can still crash on someone else's machine.

Run the change on your own machine before opening a pull request. Tell me what you tried and what you couldn't check.

### Send it yourself

Read and submit issues, comments, and pull requests yourself. If AI helped with a bug report, make sure it describes what actually happened to you.

Don't let an agent open issues or pull requests on its own. If that happens, say so and explain what still needs review. Expect the submission to be closed unless someone takes it over.

For a new feature or a big refactor, [talk it through first](CONTRIBUTING.md#before-you-start). That can save both of us quite a bit of review time.

### No AI-generated media

Icons, images, videos, sounds, color schemes, and other media need to be made by a person.

## When a contribution ignores this policy

I close pull requests that ignore this policy without reviewing the changes. I may block contributors who repeatedly send unchecked work.
