# 🔒 Privacy

Fluent Allocation shares limited places by a lottery that runs on your own machine. There is no account, no sign-in, no telemetry and no analytics. Your projects, the people and options in them and your settings stay on your machine.

The app does go online for one thing: updates. This page explains when that happens, where the request goes and what is sent.

## 📁 What is stored, and where

A project is a file (`.allocation`) that lies where you saved it. It holds the participants, the options, the settings of the lottery and the last result, and it is never uploaded.

Beside that the app remembers its settings as a plain JSON file that you can open, copy or delete:

* **Installer build:** `%LocalAppData%\FluentAllocation`
* **Portable build:** a `Persistence` folder next to `FluentAllocation.exe`
* **Microsoft Store build:** the packages own `LocalState` folder under `%LocalAppData%\Packages`, which Windows deletes together with the app when you uninstall it

This file holds your settings, the size and position of the window, the list of recent projects, the tabs that were open and how each project was looked at (its step, the widths and the sort of its tables). It names your projects by their path only; nothing of their content is copied there.

## 🌐 When the app goes online

The installer and portable builds contact only GitHub, and only in these cases. The Store build differs slightly, see [Microsoft Store version](#-microsoft-store-version).

* **On startup**, to ask `api.github.com` whether a newer release exists. This can be turned off, see below.
* **When you select the update card** in the settings, for the same question.
* **When you confirm an update**, to download the new build from the releases page on `github.com`. Nothing is downloaded before you press the update button.

Each of these is a plain read request. The app sends nothing along with it: no version number, no machine name, no settings, no project, nothing that names you.

GitHub does see the same things every website sees when you visit it: your IP address, the time and which address was asked for. It also sees the name "FluentAllocation" as the user agent. What GitHub does with that is covered by the [GitHub Privacy Statement](https://docs.github.com/en/site-policy/privacy-policies/github-privacy-statement).

Please note that an IP address counts as personal data in the EU. That is why this page exists, even though the app itself collects nothing.

## ⚙️ How to keep the app offline

Open **Settings**, expand **Fluent Allocation** under **About & Open Source**, and turn off **Check for Updates on Startup**. With that switch off the app only goes online when you ask it to:

* The update card in the same expander still checks when you select it.
* An update is still downloaded and installed when you confirm it.

## 🏪 Microsoft Store version

The Store version asks the Microsoft Store whether an update exists, in the same situations and behind the same switch as above. It still reads the latest release from `api.github.com`, but only to name the new version. When you confirm an update, the Store downloads and installs it; nothing comes from GitHub.

The Store check runs through the Store service built into Windows, which knows which version is installed, the same as for every Store app. What Microsoft does with that is covered by the [Microsoft Privacy Statement](https://privacy.microsoft.com/privacystatement). The Store can also update the app in the background on its own, as it does for all Store apps; that is a setting of the Microsoft Store, not of Fluent Allocation.
