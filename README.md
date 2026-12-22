# News scan

A small program that reads three open sources every morning, the same way every time:
Hacker News, GitHub (Trending today, and repositories created in the last day) and arXiv.
Subject: AI agents and AI coding tools. No AI is used in the program.

- `briefs/latest.md` is the newest brief, for a person.
- `briefs/latest.json` is the same with every item, for a bot.
- `NewsScan/subject.txt` is the list of subject words. Change it to change the subject.

Run it by hand: `dotnet run --project NewsScan -- --out briefs`
Tests: `dotnet test NewsScan.Tests`
