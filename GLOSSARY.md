# Kanban Studio

A personal kanban board with an AI assistant that can edit the board. Each person works in an isolated workspace of their own.

## Language

### People and workspaces

**Tenant**:
An isolated workspace that owns exactly one **Board** and the **Users** who can open it.
_Avoid_: Workspace (in code), account, organization

**User**:
Someone who signs in to a **Tenant**, either a **Registered User** or a **Guest**.
_Avoid_: Member, account

**Registered User**:
A **User** with a username and password who keeps their **Tenant** until they delete it.
_Avoid_: Member, real user

**Guest**:
A **User** who started without a username or password, marked as a guest and given a **Tenant** of their own; they can become a **Registered User** and keep their **Board**.
_Avoid_: Demo user, anonymous user, visitor

### Boards

**Board**:
The columns and cards of one **Tenant**.

**Sample Board**:
The starter content a new **Board** gets, and what "reset" restores, written in the **Locale** in use at that moment.
_Avoid_: Seed data (outside code), template, default board

### Appearance

**Theme**:
A named look for the whole app (Default, Origami, Space or Forest, and any added later); it changes appearance only, never layout or behaviour.
_Avoid_: Skin, style, dark mode

**Locale**:
The language the interface is shown in: Traditional Chinese (`zh-TW`) or English (`en`).
_Avoid_: Language setting, region

**Preferences**:
A **User**'s chosen **Theme** and **Locale**, kept with the **User** so they follow them across devices.
_Avoid_: Settings, profile
