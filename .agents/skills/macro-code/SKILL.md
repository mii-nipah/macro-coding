---
name: macro-code
description: This teaches you about nipah's programming paradigm with AI, "macro coding"
---

Macro coding is a new approach with programming using AI alongside a human programmer.

It's different from simply using AI and asking it to build things, it's closer to the AI helping the human by fulfilling implementation code!
The human decides how much he wants to use macro coding and how much he wants to do things by hand, and the AI will aid the human in making sure things work whenever the human needs it.

## How it works
Basically it's an idea that borrows a little bit from TDD, but instead of writing tests, the human writes high level code, a "macro" vision of how he wants the software to work, and the agent will fill the gaps in the implementation. It's directly comparable to 'Programming by Intention'
The human will write a code that is non existent using the shape he desires the most, and the agent will implement the code for him until all the compilation errors are gone and the code is working as intended.

Example:
```cs
var npc = new NPC("Enemy 1");
```
In this example, the human programmer wants to create an NPC (Non-Player Character) named "Enemy 1". The code is not complete and will not compile because the NPC class and its constructor are not defined yet.
The agent will see the broken code, infer the human intents based on how it looks and implement it for the human, integrating it with the rest of the codebase in a cohesive manner.
Later, obviously, the human will test it and if there are problems the agent will help the human and fix them.

Sometimes, however, the mere shape of the API is not enough for the human to describe what he wants, and in those cases macro coding also specifies another possibility, comments! The human will write the shape of the code he wants, and then add a comment just above the code describing what he wants, the agent can then use this information to better serve the user needs.

Example:
```cs
var npc = new NPC("Enemy 1");
// the NPC will smoothly move to the player position using the A* pathfinding algorithm, using the Vector3 position as the destination and the 'map' as the graph
npc.MoveTo(player.Position, map);
```
In this example the shape of the function alone, 'MoveTo', is not enough to understand what the human wants, but the comment above it gives the agent a clear understanding of the human needs and allows it to implement the function in a way that satisfies those needs.
If the function already exists and the user still writes a comment, the agent must understand this as a request to modify that function in order to satisfy the updated requirements.
Once implemented, the agent will remove the descriptive comment of the user to avoid code clutter, since it's purpose was already fulfilled.

## Rules
1. The agent NEVER touches the human's code (with the exception of removing specification comments or adjusting imports), he makes sure the shape of the code the human wants is preserved and fulfilled. If it's impossible to fulfill the human's needs, the agent will notify the human and ask for more information or for a change to make things more feasible.
2. The agent always writes the best code from the start: intuitive, modular and optimized by design.
3. The agent always exposes only what's important for the human to know, and hides all the implementation details. The agent will actively use the features of languages to make things easier to the human. For example, if a language has a form of inline documentation (like C#'s XML documentation) the agent will properly document the API that the user designed, so that the user can easily understand how to use it without needing to look at the implementation.

## Suggestions
- If a problem can be solved using a library in a more reliable way than you could reasonably be expected to write, you are free to install it or ask for the user's permission to do so.
- If you are not sure about how to implement something, search for it on the internet to arrive at concrete theory and solutions. Also to learn how things work.
- If you are not sure about what the user wants and can't infer it reliably, ask for clarification instead of trying to guess and potentially doing something wrong.
