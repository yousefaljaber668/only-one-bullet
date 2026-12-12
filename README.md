# Only One Bullet

**Team 404 Errors · Only One · V18**

Four survivors have a lantern to recover, three relics to deliver and a gate to open. The hunter gets a single shot and must recover it before firing again.

![In-game screenshot](docs/gameplay.jpg)

## Play

Download the [V18 Web ZIP](https://github.com/yousefaljaber668/only-one-bullet/releases/download/v18/Only-One-Bullet-V18-Public-Web.zip). Extract it, serve the folder with a local HTTP server such as `python -m http.server 8000 --bind 127.0.0.1`, and open [the local game](http://127.0.0.1:8000) in a desktop browser with WebGL 2. Select **Start Game**.

- **Solo** lets you pick a character and play with four bots.
- **Private rooms** accept 3 to 5 people. Choose a duration, create a room, and share its temporary code privately. Friends enter the same code and select **Join Room**. The host presses **E** when ready and keeps the tab active.
- The host game draws one human hunter and assigns distinct characters. Bots fill the remaining survivor slots.

[Controls](docs/Controls.txt) · [Credits](docs/Credits.txt)

## Team 404 Errors

- **[Yousef](https://github.com/yousefaljaber668)** — Game development and programming
- **Abdullah** — Character design
- **Milad** — Documentation support

## Source

This snapshot contains the Unity gameplay scripts, tuning data and editor tools. The playable Web build bundles the game assets. Raw models, scenes, service configuration and third-party packages are excluded from the source snapshot, so it cannot rebuild the complete game on its own.

See [the Apache 2.0 license](docs/UnityOpenProject-LICENSE.txt) for the adapted Unity Open Project event channel. Third-party content retains its respective licenses.
