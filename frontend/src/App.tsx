import { useEffect, useState } from "react";
import { AppNav } from "@/components/AppNav";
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

export default function App() {
  const [session, setSession] = useState<Session | null>(() => loadSession());
  const { applyServerPreferences } = usePreferences();

  // Any API call answered with 401 (expired or invalid token) sends the user back to sign-in.
  useEffect(() => {
    const onUnauthorized = () => setSession(null);
    window.addEventListener(UNAUTHORIZED_EVENT, onUnauthorized);
    return () => window.removeEventListener(UNAUTHORIZED_EVENT, onUnauthorized);
  }, []);

  const handleLogin = (newSession: Session) => {
    // Saved first, so any preferences pushed back to the server carry the new token.
    saveSession(newSession);
    applyServerPreferences(newSession.preferences);
    setSession(newSession);
  };

  const handleLogout = () => {
    clearSession();
    setSession(null);
  };

  return (
    <>
      <div className="deco" aria-hidden="true">
        <div className="deco-a" />
        <div className="deco-b" />
      </div>
      <AppNav username={session?.username} onLogout={handleLogout} />
      {session ? (
        <KanbanBoard key={session.username} user={session.username} />
      ) : (
        <LoginForm onLogin={handleLogin} />
      )}
    </>
  );
}
