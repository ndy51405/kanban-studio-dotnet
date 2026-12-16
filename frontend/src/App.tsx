import { useEffect, useState } from "react";
import { AppNav } from "@/components/AppNav";
import { LeaveGuestDialog, SaveAccountDialog } from "@/components/GuestDialogs";
import { KanbanBoard } from "@/components/KanbanBoard";
import { LoginForm } from "@/components/LoginForm";
import {
  clearSession,
  loadSession,
  saveSession,
  UNAUTHORIZED_EVENT,
  type Session,
} from "@/lib/api";
import { usePreferences } from "@/preferences/PreferencesProvider";

type GuestDialog = "save" | "leave" | null;

export default function App() {
  const [session, setSession] = useState<Session | null>(() => loadSession());
  const [guestDialog, setGuestDialog] = useState<GuestDialog>(null);
  const { applyServerPreferences } = usePreferences();

  // Any API call answered with 401 (expired or invalid token) sends the user back to sign-in.
  useEffect(() => {
    const onUnauthorized = () => {
      setSession(null);
      setGuestDialog(null);
    };
    window.addEventListener(UNAUTHORIZED_EVENT, onUnauthorized);
    return () => window.removeEventListener(UNAUTHORIZED_EVENT, onUnauthorized);
  }, []);

  const handleLogin = (newSession: Session) => {
    // Saved first, so any preferences pushed back to the server carry the new token.
    saveSession(newSession);
    applyServerPreferences(newSession.preferences);
    setSession(newSession);
  };

  const logOut = () => {
    clearSession();
    setSession(null);
    setGuestDialog(null);
  };

  // A Guest's board cannot be opened again after logging out, so a Guest is asked first (docs/adr/0005).
  const handleLogout = () => (session?.isGuest ? setGuestDialog("leave") : logOut());

  return (
    <>
      <div className="deco" aria-hidden="true">
        <div className="deco-a" />
        <div className="deco-b" />
      </div>
      <AppNav
        username={session?.username}
        isGuest={session?.isGuest}
        onSaveAccount={() => setGuestDialog("save")}
        onLogout={handleLogout}
      />
      {session ? (
        <KanbanBoard key={session.username} user={session.username} />
      ) : (
        <LoginForm onLogin={handleLogin} />
      )}
      {session?.isGuest && guestDialog === "save" ? (
        <SaveAccountDialog
          onSaved={(upgraded) => {
            setGuestDialog(null);
            handleLogin(upgraded);
          }}
          onClose={() => setGuestDialog(null)}
        />
      ) : null}
      {session?.isGuest && guestDialog === "leave" ? (
        <LeaveGuestDialog onSave={() => setGuestDialog("save")} onLeave={logOut} onClose={() => setGuestDialog(null)} />
      ) : null}
    </>
  );
}
