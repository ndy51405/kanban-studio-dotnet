import { useEffect, useId, useRef, useState, type ReactNode, type RefObject } from "react";
import clsx from "clsx";
import { LOCALES, type Locale } from "@/i18n";
import { usePreferences } from "@/preferences/PreferencesProvider";
import { THEMES, findTheme, type ThemeDefinition } from "@/themes/registry";

export interface AppNavProps {
  /** The signed-in user's name; no user menu when absent (the sign-in page). */
  username?: string;
  /** A Guest: the menu shows "Guest" instead of the generated name, and offers to save the board as an account. */
  isGuest?: boolean;
  onSaveAccount?: () => void;
  onLogout?: () => void;
}

const LOCALE_SHORT: Record<Locale, string> = { "zh-TW": "中", en: "EN" };

/** Closes a popover on Escape or a press outside `ref`. */
function useDismiss(ref: RefObject<HTMLElement | null>, open: boolean, close: () => void) {
  useEffect(() => {
    if (!open) {
      return;
    }
    const onPointer = (event: PointerEvent) => {
      if (!ref.current?.contains(event.target as Node)) close();
    };
    const onKey = (event: KeyboardEvent) => {
      if (event.key === "Escape") close();
    };
    document.addEventListener("pointerdown", onPointer);
    document.addEventListener("keydown", onKey);
    return () => {
      document.removeEventListener("pointerdown", onPointer);
      document.removeEventListener("keydown", onKey);
    };
  }, [ref, open, close]);
}

const Chevron = () => (
  <svg viewBox="0 0 24 24" className="h-3.5 w-3.5 text-(--ink-muted)" fill="none" stroke="currentColor" strokeWidth="2" strokeLinecap="round" strokeLinejoin="round" aria-hidden="true">
    <path d="m6 9 6 6 6-6" />
  </svg>
);

const Swatch = ({ theme }: { theme: ThemeDefinition }) => (
  <span className="inline-flex h-3.5 w-[26px] shrink-0 overflow-hidden rounded border border-(--line-strong)" aria-hidden="true">
    {theme.swatch.map((color) => (
      <i key={color} className="flex-1" style={{ background: color }} />
    ))}
  </span>
);

const navButtonClass =
  "nav-btn inline-flex h-[38px] items-center gap-2 whitespace-nowrap rounded-(--radius-small) border border-(--line-strong) bg-(--card) px-3 text-[13px] font-semibold text-(--ink) transition hover:border-(--link) focus-visible:outline-2 focus-visible:outline-offset-2 focus-visible:outline-(--focus)";

const menuClass =
  "menu absolute right-0 top-[calc(100%+8px)] z-[60] min-w-[230px] rounded-(--radius-small) border border-(--line-strong) bg-(--card) p-1.5 shadow-(--shadow-pop)";

const menuItemClass =
  "flex w-full items-center gap-2.5 rounded-lg px-2.5 py-2 text-left text-sm text-(--ink) transition hover:bg-(--field) focus-visible:bg-(--field) focus-visible:outline-none";

function LocaleSwitch() {
  const { locale, setLocale, t } = usePreferences();
  const names: Record<Locale, string> = { "zh-TW": t("nav.localeZh"), en: t("nav.localeEn") };
  return (
    <div role="group" aria-label={t("nav.locale")} className="seg inline-flex rounded-(--radius-small) border border-(--line-strong) bg-(--field) p-[3px]">
      {LOCALES.map((option) => (
        <button
          key={option}
          type="button"
          lang={option}
          aria-pressed={locale === option}
          aria-label={names[option]}
          onClick={() => setLocale(option)}
          className={clsx(
            "min-w-10 rounded-[calc(var(--radius-small)-3px)] px-2.5 py-1 text-[13px] font-semibold transition focus-visible:outline-2 focus-visible:outline-(--focus)",
            locale === option ? "bg-(--card) text-(--ink) shadow-sm" : "text-(--ink-muted) hover:text-(--ink)"
          )}
        >
          {LOCALE_SHORT[option]}
        </button>
      ))}
    </div>
  );
}

function Popover({
  label,
  trigger,
  children,
}: {
  label: string;
  trigger: (props: { open: boolean; toggle: () => void; menuId: string }) => ReactNode;
  children: (close: () => void) => ReactNode;
}) {
  const [open, setOpen] = useState(false);
  const ref = useRef<HTMLDivElement>(null);
  const menuId = useId();
  const close = () => setOpen(false);
  useDismiss(ref, open, close);
  return (
    <div ref={ref} className="relative">
      {trigger({ open, toggle: () => setOpen((value) => !value), menuId })}
      {open ? (
        <div id={menuId} role="menu" aria-label={label} className={menuClass}>
          {children(close)}
        </div>
      ) : null}
    </div>
  );
}

function ThemeMenu() {
  const { theme, setTheme, t } = usePreferences();
  const current = findTheme(theme) ?? THEMES[0];
  const currentName = t(current.labelKey);
  return (
    <Popover
      label={t("nav.theme")}
      trigger={({ open, toggle, menuId }) => (
        <button
          type="button"
          className={navButtonClass}
          aria-haspopup="menu"
          aria-expanded={open}
          aria-controls={open ? menuId : undefined}
          aria-label={t("nav.themeMenu", { name: currentName })}
          onClick={toggle}
        >
          <Swatch theme={current} />
          <span>{currentName}</span>
          <Chevron />
        </button>
      )}
    >
      {(close) => (
        <>
          <p className="px-2.5 pb-1 pt-2 text-[11px] font-bold uppercase tracking-[0.08em] text-(--ink-muted)">{t("nav.theme")}</p>
          {THEMES.map((option) => (
            <button
              key={option.id}
              type="button"
              role="menuitemradio"
              aria-checked={option.id === current.id}
              className={menuItemClass}
              onClick={() => {
                setTheme(option.id);
                close();
              }}
            >
              <Swatch theme={option} />
              <span>{t(option.labelKey)}</span>
              {option.id === current.id ? (
                <svg viewBox="0 0 24 24" className="ml-auto h-4 w-4 text-(--link)" fill="none" stroke="currentColor" strokeWidth="2" strokeLinecap="round" strokeLinejoin="round" aria-hidden="true">
                  <path d="M20 6 9 17l-5-5" />
                </svg>
              ) : null}
            </button>
          ))}
        </>
      )}
    </Popover>
  );
}

function UserMenu({ username, isGuest, onSaveAccount, onLogout }: Omit<AppNavProps, "username"> & { username: string }) {
  const { t } = usePreferences();
  // Being a Guest is the flag, never the generated guest-xxxxxxxx name (docs/adr/0005).
  const shownName = isGuest ? t("nav.guest") : username;
  return (
    <Popover
      label={t("nav.account", { name: shownName })}
      trigger={({ open, toggle, menuId }) => (
        <button
          type="button"
          className={navButtonClass}
          aria-haspopup="menu"
          aria-expanded={open}
          aria-controls={open ? menuId : undefined}
          aria-label={t("nav.account", { name: shownName })}
          onClick={toggle}
        >
          <span className="avatar grid h-6 w-6 place-items-center rounded-full bg-(--accent) text-xs font-bold text-(--accent-ink)" aria-hidden="true">
            {shownName.slice(0, 1).toUpperCase()}
          </span>
          <span className="max-w-[9em] truncate">{shownName}</span>
          <Chevron />
        </button>
      )}
    >
      {(close) => (
        <>
          <div className="mb-1 border-b border-(--line) px-2.5 py-2.5 text-[13px] text-(--ink-muted)">
            {isGuest ? (
              <>
                <strong className="block text-sm text-(--ink)">{shownName}</strong>
                <span className="mt-1 block max-w-[17rem] text-xs leading-5">{t("nav.guestHint")}</span>
              </>
            ) : (
              <>
                {t("nav.signedInAs")}
                <strong className="block truncate text-sm text-(--ink)">{username}</strong>
              </>
            )}
          </div>
          {isGuest ? (
            <button
              type="button"
              role="menuitem"
              className={clsx(menuItemClass, "font-semibold text-(--link)")}
              onClick={() => {
                close();
                onSaveAccount?.();
              }}
            >
              <svg viewBox="0 0 24 24" className="h-4 w-4" fill="none" stroke="currentColor" strokeWidth="2" strokeLinecap="round" strokeLinejoin="round" aria-hidden="true">
                <path d="M19 21H5a2 2 0 0 1-2-2V5a2 2 0 0 1 2-2h11l5 5v11a2 2 0 0 1-2 2zM17 21v-8H7v8M7 3v5h8" />
              </svg>
              {t("nav.saveAccount")}
            </button>
          ) : null}
          <button
            type="button"
            role="menuitem"
            className={clsx(menuItemClass, "text-(--danger-ink)")}
            onClick={() => {
              close();
              onLogout?.();
            }}
          >
            <svg viewBox="0 0 24 24" className="h-4 w-4" fill="none" stroke="currentColor" strokeWidth="2" strokeLinecap="round" strokeLinejoin="round" aria-hidden="true">
              <path d="M9 21H5a2 2 0 0 1-2-2V5a2 2 0 0 1 2-2h4M16 17l5-5-5-5M21 12H9" />
            </svg>
            {t("nav.logOut")}
          </button>
        </>
      )}
    </Popover>
  );
}

/** The sticky top bar on every screen: brand, Locale, Theme and, once signed in, the user menu. */
export function AppNav({ username, isGuest, onSaveAccount, onLogout }: AppNavProps) {
  const { t } = usePreferences();
  const [settingsOpen, setSettingsOpen] = useState(false);
  const settingsRef = useRef<HTMLDivElement>(null);
  const settingsId = useId();
  useDismiss(settingsRef, settingsOpen, () => setSettingsOpen(false));

  return (
    <header className="nav sticky top-0 z-40 flex h-16 items-center justify-between gap-4 border-b border-(--line) bg-(--nav) px-6 backdrop-blur max-[720px]:gap-2 max-[720px]:px-3.5">
      <span className="brand flex min-w-0 items-center gap-2.5 font-display text-[17px] font-semibold tracking-[-0.01em] text-(--on-nav) max-[720px]:text-[15px]">
        <span className="brand-mark h-2.5 w-2.5 shrink-0 rounded-full bg-(--marker)" aria-hidden="true" />
        <span className="truncate">{t("nav.brand")}</span>
      </span>

      <div className="flex items-center gap-2.5 max-[720px]:gap-1.5">
        <div ref={settingsRef} className="relative">
          <button
            type="button"
            className="hidden h-9 w-9 place-items-center rounded-(--radius-small) border border-[color-mix(in_srgb,var(--on-nav)_30%,transparent)] text-(--on-nav) max-[720px]:grid"
            aria-label={t("nav.settings")}
            aria-expanded={settingsOpen}
            aria-controls={settingsId}
            onClick={() => setSettingsOpen((value) => !value)}
          >
            <svg viewBox="0 0 24 24" className="h-4 w-4" fill="none" stroke="currentColor" strokeWidth="2" strokeLinecap="round" aria-hidden="true">
              <path d="M4 6h10M18 6h2M4 12h4M12 12h8M4 18h12" />
              <circle cx="16" cy="6" r="2" />
              <circle cx="10" cy="12" r="2" />
              <circle cx="18" cy="18" r="2" />
            </svg>
          </button>
          {/* Inline on wide screens; on phones a sheet under the bar, opened by the button above. */}
          <div
            id={settingsId}
            className={clsx(
              "flex items-center gap-2.5",
              "max-[720px]:fixed max-[720px]:inset-x-0 max-[720px]:top-16 max-[720px]:justify-between max-[720px]:border-b max-[720px]:border-(--line-strong) max-[720px]:bg-(--card) max-[720px]:px-3.5 max-[720px]:py-3 max-[720px]:shadow-(--shadow-pop)",
              !settingsOpen && "max-[720px]:hidden"
            )}
          >
            <LocaleSwitch />
            <ThemeMenu />
          </div>
        </div>

        {username ? (
          <>
            <span className="h-6 w-px bg-[color-mix(in_srgb,var(--on-nav)_22%,transparent)] max-[720px]:hidden" aria-hidden="true" />
            <UserMenu username={username} isGuest={isGuest} onSaveAccount={onSaveAccount} onLogout={onLogout} />
          </>
        ) : null}
      </div>
    </header>
  );
}
