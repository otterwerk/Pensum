<h1 align="right">
  <picture>
    <source media="(prefers-color-scheme: dark)" srcset="docs/images/chamomile-dark.svg">
    <img alt="Pensum. Calmilla, an otter with a chamomile by her ear, stands in a field of chamomile" src="docs/images/chamomile-light.svg" width="100%">
  </picture>
  <br>
  <a href="https://github.com/otterwerk"><picture>
    <source media="(prefers-color-scheme: dark)" srcset="docs/brand/otterwerk-line-dark.svg">
    <img alt="An Otterwerk app. Made by otters, with love." src="docs/brand/otterwerk-line-light.svg" height="42">
  </picture></a>
</h1>

A calm planner that never puts more on your day than fits, for Windows and Linux. *Pensum* is the work you set yourself
for a day.

**Calmilla** is the otter who keeps you company. She says one calm line that fits the moment, and then she is quiet again.

<picture>
  <source media="(prefers-color-scheme: dark)" srcset="docs/images/day-dark.png">
  <img alt="The day: how full it is, Calmilla, the current item and what comes next" src="docs/images/day-light.png">
</picture>

## Install it

Take the newest files from [Releases](https://github.com/otterwerk/Pensum/releases). Pensum is young, so expect rough edges.

| System | File |
|---|---|
| Windows | `Pensum-…-x64.msi`. It is not signed, so SmartScreen warns the first time |
| Debian, Ubuntu | the `.deb` |
| Fedora | the `.rpm` |
| Bazzite and other systems you can't install packages on | the `.flatpak` or the AppImage |

Pensum looks for new versions once a day and updates from inside the app. You can switch that off in the settings.

## What it does

**One thing at a time.** The day shows the current item large and what comes after it. When something comes up, Pensum
remembers where you stopped. [Your day](docs/DAY.md)

With Dockhand, the current item, focus mode and the room left today sit on your keys. [Keys on your deck](docs/DECK.md)

**Not more than fits.** Each item has hours, and each day has the hours you really have for your own work. A guess is marked with
a ~, and you can change it.

**Help with planning.** *Plan my day* suggests what to add, with the reason for each. *What can wait?* helps when a day is
too full. Add your releases, and Pensum says whether the work still fits before the date.

**Your week, without a timetable.** Take items into your week, and from there into your day.

<picture>
  <source media="(prefers-color-scheme: dark)" srcset="docs/images/week-dark.png">
  <img alt="The week: what is for today and what is for later" src="docs/images/week-light.png">
</picture>

**A backlog you can read.** All lists on one page, each sorted by priority, with what your colleagues have at the bottom.
Give each list a colour and a sign.

<picture>
  <source media="(prefers-color-scheme: dark)" srcset="docs/images/backlog-dark.png">
  <img alt="The backlog with its lists as cards on one page" src="docs/images/backlog-light.png">
</picture>

## Where your work comes from

Your own thoughts go in from the top bar. Work items come from **Azure DevOps**, the first source Pensum reads: pick your
queries from a tree and each becomes a list. If you allow it, a free item is assigned to you when it enters your day, and
your own buttons, like *Test OK*, change it there. [Connect to Azure DevOps](docs/AZURE.md), which has not yet been tried
against a real organization.

It speaks English and German and has a light and a dark look. Your plan stays on your own computer. Until you connect, it shows invented sample items.

[Build it yourself](docs/DEVELOPING.md)
