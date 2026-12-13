import { useEffect, useState } from "react";
import { KanbanBoard } from "@/components/KanbanBoard";
import { LoginForm } from "@/components/LoginForm";
import {
  clearSession,
  loadSession,
  saveSession,
  UNAUTHORIZED_EVENT,
  type Session,
} from "@/lib/api";

export default function App() {
  const [session, setSession] = useState<Session | null>(() => loadSession());

  // Any API call answered with 401 (expired or invalid token) sends the user back to sign-in.
  useEffect(() => {
    const onUnauthorized = () => setSession(null);
    window.addEventListener(UNAUTHORIZED_EVENT, onUnauthorized);
    return () => window.removeEventListener(UNAUTHORIZED_EVENT, onUnauthorized);
  }, []);

  const handleLogin = (newSession: Session) => {
    saveSession(newSession);
    setSession(newSession);
  };

  const handleLogout = () => {
    clearSession();
    setSession(null);
  };

  if (!session) {
    return <LoginForm onLogin={handleLogin} />;
  }

  return <KanbanBoard key={session.username} user={session.username} onLogout={handleLogout} />;
}
