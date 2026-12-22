# Security

## Reporting a problem

[Report a security problem privately on GitHub](https://github.com/zerebos/zinc/security/advisories/new). Please keep the details out of public issues and discussions.

Tell me which part of Zinc is affected, how to reproduce the problem, and which version you're using (`Settings > About`). If you include a debug log, check it for private details like folder names and window titles first.

## What counts

If a program, file, or web page can do something through Zinc that you didn't give it permission to do, I'd like to hear about it. Here are a few examples.

- Terminal output runs a command, reads the clipboard, or writes a file without permission.
- Clicking a link opens something other than the intended destination.
- Another user on the same PC can send commands to your Zinc session through `zn`.

Security issues in the installer and update process count too.

## Supported versions

Security fixes go into the latest release. Older releases and test builds don't receive fixes.

If you used the installer, you can check for updates under `Settings > About > Updates`. If you're using a portable copy, [download the latest zip](https://github.com/zerebos/zinc/releases/latest) and extract it to a new folder.
