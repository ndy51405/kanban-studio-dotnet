import { useEffect, useId, useRef, useState, type FormEvent, type ReactNode } from "react";
import { upgradeGuest, type Session } from "@/lib/api";
import { usePreferences } from "@/preferences/PreferencesProvider";

const MIN_PASSWORD_LENGTH = 8;

const inputClass =
  "w-full rounded-(--radius-control) border border-(--line) bg-(--field) px-4 py-3 text-sm text-(--ink) placeholder:text-(--ink-muted) transition focus:border-(--link) focus:outline-none focus:ring-2 focus:ring-[color-mix(in_srgb,var(--link)_22%,transparent)]";

const labelClass = "text-xs font-semibold uppercase tracking-wider text-(--ink)";

const primaryClass =
  "btn-primary rounded-(--radius-control) bg-(--accent) px-5 py-3 text-sm font-semibold text-(--accent-ink) shadow-sm transition hover:brightness-105 focus:outline-none focus:ring-2 focus:ring-[color-mix(in_srgb,var(--accent)_40%,transparent)] disabled:opacity-50";

const secondaryClass =
  "rounded-(--radius-control) border border-(--line-strong) bg-(--card) px-5 py-3 text-sm font-semibold text-(--ink) transition hover:bg-(--field) focus:outline-none focus:ring-2 focus:ring-(--focus)";

/** A centred dialog over a dimmed page; Escape or a press on the backdrop closes it, focus returns afterwards. */
function Modal({ title, lede, onClose, children }: { title: string; lede: string; onClose: () => void; children: ReactNode }) {
  const titleId = useId();
  const ledeId = useId();
  const panelRef = useRef<HTMLDivElement>(null);
  // Read through a ref, so a new onClose from a re-render does not move focus back to the first field.
  const onCloseRef = useRef(onClose);
  onCloseRef.current = onClose;

  useEffect(() => {
    const opener = document.activeElement as HTMLElement | null;
    panelRef.current?.querySelector<HTMLElement>("input, button")?.focus();
    const onKey = (event: KeyboardEvent) => {
      if (event.key === "Escape") onCloseRef.current();
    };
    document.addEventListener("keydown", onKey);
    return () => {
      document.removeEventListener("keydown", onKey);
      opener?.focus?.();
    };
  }, []);

  return (
    <div
      className="fixed inset-0 z-[70] grid place-items-center bg-[color-mix(in_srgb,var(--ink)_38%,transparent)] p-4"
      onPointerDown={(event) => {
        if (event.target === event.currentTarget) onClose();
      }}
    >
      <div
        ref={panelRef}
        role="dialog"
        aria-modal="true"
        aria-labelledby={titleId}
        aria-describedby={ledeId}
        className="panel w-full max-w-md rounded-(--radius-panel) border border-(--line) bg-(--card) p-8 shadow-(--shadow-pop) max-[720px]:p-6"
      >
        <h2 id={titleId} className="font-display text-2xl font-semibold text-(--ink)">
          {title}
        </h2>
        <p id={ledeId} className="mt-2 text-sm leading-6 text-(--ink-muted)">
          {lede}
        </p>
        {children}
      </div>
    </div>
  );
}

/** Saves the Guest's board under a username and password of their choosing (POST /api/auth/upgrade). */
export function SaveAccountDialog({ onSaved, onClose }: { onSaved: (session: Session) => void; onClose: () => void }) {
  const { t } = usePreferences();
  const [username, setUsername] = useState("");
  const [password, setPassword] = useState("");
  const [error, setError] = useState<string | null>(null);
  const [saving, setSaving] = useState(false);

  const handleSubmit = async (event: FormEvent<HTMLFormElement>) => {
    event.preventDefault();
    setSaving(true);
    setError(null);
    try {
      onSaved(await upgradeGuest({ username: username.trim(), password }));
    } catch (err) {
      // The server's own message is shown as it is (docs/adr/0002); ours is translated.
      setError(err instanceof Error && err.message ? err.message : t("guest.saveFailed"));
      setSaving(false);
    }
  };

  return (
    <Modal title={t("guest.saveTitle")} lede={t("guest.saveLede")} onClose={onClose}>
      {error ? (
        <div
          role="alert"
          className="mt-5 rounded-(--radius-control) border border-(--danger-line) bg-(--danger-bg) p-4 text-xs font-medium text-(--danger-ink)"
        >
          {error}
        </div>
      ) : null}
      <form onSubmit={handleSubmit} className="mt-5 flex flex-col gap-4">
        <div className="flex flex-col gap-1.5">
          <label htmlFor="upgrade-username" className={labelClass}>
            {t("login.username")}
          </label>
          <input
            id="upgrade-username"
            type="text"
            required
            minLength={3}
            maxLength={32}
            autoComplete="username"
            spellCheck={false}
            autoCapitalize="none"
            value={username}
            onChange={(e) => setUsername(e.target.value)}
            placeholder={t("login.usernameHint")}
            className={inputClass}
          />
        </div>
        <div className="flex flex-col gap-1.5">
          <label htmlFor="upgrade-password" className={labelClass}>
            {t("login.password")}
          </label>
          <input
            id="upgrade-password"
            type="password"
            required
            minLength={MIN_PASSWORD_LENGTH}
            autoComplete="new-password"
            value={password}
            onChange={(e) => setPassword(e.target.value)}
            placeholder={t("login.passwordHint", { min: MIN_PASSWORD_LENGTH })}
            className={inputClass}
          />
        </div>
        <div className="mt-2 flex flex-wrap justify-end gap-3">
          <button type="button" onClick={onClose} className={secondaryClass}>
            {t("guest.cancel")}
          </button>
          <button type="submit" disabled={saving} className={primaryClass}>
            {saving ? t("guest.saving") : t("guest.save")}
          </button>
        </div>
      </form>
    </Modal>
  );
}

/** Asked before a Guest logs out: after that nobody can open their board again (docs/adr/0005). */
export function LeaveGuestDialog({
  onSave,
  onLeave,
  onClose,
}: {
  onSave: () => void;
  onLeave: () => void;
  onClose: () => void;
}) {
  const { t } = usePreferences();
  return (
    <Modal title={t("guest.leaveTitle")} lede={t("guest.leaveLede")} onClose={onClose}>
      <div className="mt-6 flex flex-wrap justify-end gap-3">
        <button type="button" onClick={onClose} className={secondaryClass}>
          {t("guest.cancel")}
        </button>
        <button
          type="button"
          onClick={onLeave}
          className="rounded-(--radius-control) border border-(--danger-line) bg-(--danger-bg) px-5 py-3 text-sm font-semibold text-(--danger-ink) transition hover:brightness-95 focus:outline-none focus:ring-2 focus:ring-(--focus)"
        >
          {t("guest.leaveAnyway")}
        </button>
        <button type="button" onClick={onSave} className={primaryClass}>
          {t("guest.leaveSave")}
        </button>
      </div>
    </Modal>
  );
}
