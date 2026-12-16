/**
 * English strings, and the shape every other dictionary must match (docs/adr/0002).
 * `{name}` marks a value filled in by t(key, { name }).
 */
export const en = {
  // Navigation bar
  "nav.brand": "Andy's Kanban Studio",
  "nav.locale": "Language",
  "nav.localeZh": "Traditional Chinese",
  "nav.localeEn": "English",
  "nav.theme": "Theme",
  "nav.themeMenu": "Theme: {name}",
  "nav.settings": "Display settings",
  "nav.account": "Account menu for {name}",
  "nav.signedInAs": "Signed in as",
  "nav.logOut": "Log out",
  "nav.guest": "Guest",
  "nav.guestHint": "Only this browser can open this board until you save it as an account.",
  "nav.saveAccount": "Save as account",

  // Themes
  "theme.default": "Default",
  "theme.origami": "Origami",
  "theme.space": "Space",
  "theme.forest": "Forest",

  // Sign-in and registration
  "login.signInTitle": "Sign In",
  "login.registerTitle": "Create Account",
  "login.signInLede": "Enter your credentials to access your project board.",
  "login.registerLede": "Get your own workspace with a fresh sample board.",
  "login.username": "Username",
  "login.password": "Password",
  "login.usernameHint": "3-32 letters, digits, . _ -",
  "login.passwordHint": "At least {min} characters",
  "login.demoLabel": "Demo login:",
  "login.demoUsername": "username",
  "login.demoPassword": "password",
  "login.demoFill": "Fill",
  "login.signIn": "Sign In",
  "login.signingIn": "Signing in...",
  "login.register": "Create Account",
  "login.registering": "Creating account...",
  "login.newHere": "New here?",
  "login.createAccount": "Create an account",
  "login.haveAccount": "Already have an account?",
  "login.signInLink": "Sign in",
  "login.signInFailed": "Invalid username or password",
  "login.registerFailed": "Could not create the account",
  "login.or": "or",
  "login.guest": "Try it as a guest",
  "login.guestSub": "No sign-up. You get your own sample board right away.",
  "login.guestStarting": "Preparing your board...",
  "login.guestFailed": "Could not start a guest session",

  // Guest: save as account, and leaving
  "guest.saveTitle": "Save as account",
  "guest.saveLede": "Choose a username and password. Your board stays exactly as it is.",
  "guest.save": "Save account",
  "guest.saving": "Saving...",
  "guest.saveFailed": "Could not save the account",
  "guest.cancel": "Cancel",
  "guest.leaveTitle": "Log out of the guest board?",
  "guest.leaveLede": "After you log out nobody can open this board again, not even you. Save it as an account first to keep it.",
  "guest.leaveSave": "Save as account",
  "guest.leaveAnyway": "Log out anyway",

  // Board
  "board.loading": "Loading board...",
  "board.title": "Kanban Studio",
  "board.description":
    "Keep momentum visible. Rename columns, drag cards between stages, and capture quick notes without getting buried in settings.",
  "board.aiAssistant": "AI Assistant",
  "board.reset": "Reset to sample",
  "board.resetting": "Resetting...",
  "board.resetConfirm": "Reset the board to the sample data? Your changes will be lost.",
  "board.dismiss": "Dismiss",
  "board.loadFailed": "Failed to load latest board data. Using local state.",
  "board.saveFailed": "Failed to save changes to the server.",
  "board.resetFailed": "Failed to reset the board.",
  "board.cardLimit": "The board already has {max} cards, the most it can hold.",
  "board.noDetails": "No details yet.",

  // Columns
  "column.cardCount": "{count} cards",
  "column.titleLabel": "Column title",
  "column.empty": "Drop a card here",

  // Cards
  "card.titleLabel": "Edit card title",
  "card.detailsLabel": "Edit card details",
  "card.save": "Save",
  "card.cancel": "Cancel",
  "card.edit": "Edit",
  "card.editLabel": "Edit {title}",
  "card.remove": "Remove",
  "card.deleteLabel": "Delete {title}",

  // New card form
  "newCard.open": "Add a card",
  "newCard.titlePlaceholder": "Card title",
  "newCard.detailsPlaceholder": "Details",
  "newCard.add": "Add card",
  "newCard.cancel": "Cancel",
  "newCard.limitReached": "Card limit reached ({max} max)",
  "newCard.limitAlert": "The board already has {max} cards, the most it can hold. Delete a card before adding another.",

  // AI chat sidebar
  "chat.label": "AI Chat Sidebar",
  "chat.title": "Kanban Copilot",
  "chat.close": "Close AI Assistant",
  "chat.usageLeft": "AI requests left today: {left} / {limit}",
  "chat.usageDefault": "Daily limit: {limit} AI requests",
  "chat.resetsAt": "Resets at {time}",
  "chat.emptyTitle": "Ask me to manage your board",
  "chat.emptyBody": "I can create cards, move them between stages, edit descriptions, or summarize progress.",
  "chat.suggested": "Suggested prompts:",
  "chat.suggestion1": "Add a card 'Prepare demo slides' to Backlog",
  "chat.suggestion2": "Move 'Align roadmap themes' to In Progress",
  "chat.suggestion3": "What cards do I have in Progress?",
  "chat.olderDropped": "Older messages are no longer sent to the AI",
  "chat.boardUpdated": "Board updated",
  "chat.changeUndone": "Change undone",
  "chat.undo": "Undo",
  "chat.undoing": "Undoing...",
  "chat.undoLabel": "Undo AI board change",
  "chat.thinking": "Thinking...",
  "chat.sendFailed": "Failed to contact AI",
  "chat.undoFailed": "Failed to undo the AI change",
  "chat.quotaUsed": "You have used all {limit} AI requests for today. The limit resets at {time}.",
  "chat.inputLabel": "Message to AI",
  "chat.placeholder": "Ask AI to update cards or answer questions...",
  "chat.placeholderLimit": "Daily AI limit reached",
  "chat.send": "Send",
  "chat.historyNote": "AI sees your last {count} messages",
} as const;

export type MessageKey = keyof typeof en;
export type Messages = Record<MessageKey, string>;
