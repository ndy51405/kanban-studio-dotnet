import { useState } from "react";
import { loginUser, registerUser, type Session } from "@/lib/api";
import { usePreferences } from "@/preferences/PreferencesProvider";

interface LoginFormProps {
  onLogin: (session: Session) => void;
}

type Mode = "signin" | "register";

const MIN_PASSWORD_LENGTH = 8;

const inputClass =
  "w-full rounded-(--radius-control) border border-(--line) bg-(--field) px-4 py-3 text-sm text-(--ink) placeholder:text-(--ink-muted) transition focus:border-(--link) focus:outline-none focus:ring-2 focus:ring-[color-mix(in_srgb,var(--link)_22%,transparent)]";

const labelClass = "text-xs font-semibold uppercase tracking-wider text-(--ink)";

export const LoginForm = ({ onLogin }: LoginFormProps) => {
  const { locale, t } = usePreferences();
  const [mode, setMode] = useState<Mode>("signin");
  const [username, setUsername] = useState("");
  const [password, setPassword] = useState("");
  const [error, setError] = useState<string | null>(null);
  const [loading, setLoading] = useState(false);

  const isRegister = mode === "register";

  const switchMode = () => {
    setMode(isRegister ? "signin" : "register");
    setError(null);
  };

  const handleSubmit = async (event: React.FormEvent<HTMLFormElement>) => {
    event.preventDefault();
    setLoading(true);
    setError(null);

    try {
      const credentials = { username: username.trim(), password };
      const session = isRegister
        ? await registerUser({ ...credentials, locale })
        : await loginUser(credentials);
      onLogin(session);
    } catch (err) {
      // The server's own message is shown as it is (docs/adr/0002); ours is translated.
      const fallback = isRegister ? t("login.registerFailed") : t("login.signInFailed");
      setError(err instanceof Error && err.message ? err.message : fallback);
    } finally {
      setLoading(false);
    }
  };

  return (
    <main className="relative z-[1] flex min-h-[calc(100vh-4rem)] items-center justify-center px-4 py-12">
      <section
        aria-labelledby="login-title"
        className="panel login-card relative w-full max-w-md rounded-(--radius-panel) border border-(--line) bg-(--panel) p-8 shadow-(--shadow-panel) backdrop-blur sm:p-10"
      >
        <h1 id="login-title" className="font-display text-3xl font-semibold text-(--ink)">
          {isRegister ? t("login.registerTitle") : t("login.signInTitle")}
        </h1>
        <p className="mt-2 text-sm text-(--ink-muted)">
          {isRegister ? t("login.registerLede") : t("login.signInLede")}
        </p>

        {error ? (
          <div
            role="alert"
            className="mt-6 rounded-(--radius-control) border border-(--danger-line) bg-(--danger-bg) p-4 text-xs font-medium text-(--danger-ink)"
          >
            {error}
          </div>
        ) : null}

        <form onSubmit={handleSubmit} className="mt-6 flex flex-col gap-4">
          <div className="flex flex-col gap-1.5">
            <label htmlFor="username" className={labelClass}>
              {t("login.username")}
            </label>
            <input
              id="username"
              name="username"
              type="text"
              required
              autoComplete="username"
              spellCheck={false}
              autoCapitalize="none"
              minLength={isRegister ? 3 : undefined}
              maxLength={isRegister ? 32 : undefined}
              value={username}
              onChange={(e) => setUsername(e.target.value)}
              placeholder={isRegister ? t("login.usernameHint") : "user"}
              className={inputClass}
            />
          </div>

          <div className="flex flex-col gap-1.5">
            <label htmlFor="password" className={labelClass}>
              {t("login.password")}
            </label>
            <input
              id="password"
              name="password"
              type="password"
              required
              autoComplete={isRegister ? "new-password" : "current-password"}
              minLength={isRegister ? MIN_PASSWORD_LENGTH : undefined}
              value={password}
              onChange={(e) => setPassword(e.target.value)}
              placeholder={isRegister ? t("login.passwordHint", { min: MIN_PASSWORD_LENGTH }) : "••••••••"}
              className={inputClass}
            />
          </div>

          {/* The seeded user/password account only exists in local development. */}
          {import.meta.env.DEV && !isRegister ? (
            <button
              type="button"
              onClick={() => {
                setUsername("user");
                setPassword("password");
                setError(null);
              }}
              className="mt-2 flex w-full items-center justify-between rounded-(--radius-control) border border-(--line) bg-(--field) px-4 py-3 text-left text-xs text-(--ink-muted) transition hover:border-(--link) hover:bg-(--card) focus:outline-none focus:ring-2 focus:ring-[color-mix(in_srgb,var(--link)_22%,transparent)]"
            >
              <span>
                <span className="font-semibold text-(--link)">{t("login.demoLabel")}</span>{" "}
                {t("login.demoUsername")} <code className="font-mono text-(--ink)">user</code> / {t("login.demoPassword")}{" "}
                <code className="font-mono text-(--ink)">password</code>
              </span>
              <span className="rounded-lg border border-(--line) bg-(--card) px-2 py-1 text-[11px] font-semibold uppercase tracking-wider text-(--link)">
                {t("login.demoFill")}
              </span>
            </button>
          ) : null}

          <button
            type="submit"
            disabled={loading}
            className="btn-primary mt-2 w-full rounded-(--radius-control) bg-(--accent) px-6 py-3.5 text-sm font-semibold text-(--accent-ink) shadow-sm transition hover:brightness-105 focus:outline-none focus:ring-2 focus:ring-[color-mix(in_srgb,var(--accent)_40%,transparent)] disabled:opacity-50"
          >
            {isRegister
              ? loading
                ? t("login.registering")
                : t("login.register")
              : loading
                ? t("login.signingIn")
                : t("login.signIn")}
          </button>
        </form>

        <p className="mt-6 text-center text-xs text-(--ink-muted)">
          {isRegister ? t("login.haveAccount") : t("login.newHere")}{" "}
          <button
            type="button"
            onClick={switchMode}
            className="font-semibold text-(--link) hover:underline focus:outline-none focus:ring-2 focus:ring-[color-mix(in_srgb,var(--link)_22%,transparent)]"
          >
            {isRegister ? t("login.signInLink") : t("login.createAccount")}
          </button>
        </p>
      </section>
    </main>
  );
};
