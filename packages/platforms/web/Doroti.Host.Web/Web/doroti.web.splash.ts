interface SplashParts {
  splash: HTMLElement;
  status: HTMLElement;
  retry: HTMLButtonElement;
}

/**
 * Show the startup overlay outside #app, whose children the engine replaces.
 * A #doroti-splash already in the HTML (painted before any script ran) is
 * adopted; with the splash disabled it is removed.
 */
export function attachDorotiSplash(enabled = true): { complete(): void; fail(): void } {
  const existing = document.getElementById("doroti-splash");
  if (!enabled) {
    existing?.remove();
    return { complete() {}, fail() {} };
  }

  const { splash, status, retry } = existing ? adoptSplash(existing) : createSplash();
  const app = document.getElementById("app");
  if (!splash.isConnected || app?.contains(splash)) document.body.append(splash);
  splash.dataset.dorotiSplashState = "loading";
  app?.setAttribute("aria-busy", "true");
  const reload = (): void => location.reload();
  retry.addEventListener("click", reload);
  let settled = false;

  const fail = (): void => {
    if (settled) return;
    settled = true;
    globalThis.removeEventListener("doroti-first-frame", dismiss);
    globalThis.removeEventListener("doroti-runtime-state", runtimeState);
    app?.removeAttribute("aria-busy");
    splash.dataset.dorotiSplashState = "failed";
    status.setAttribute("role", "alert");
    status.textContent = "Unable to start Doroti. Please try again.";
    retry.hidden = false;
  };
  const runtimeState = (event: Event): void => {
    if ((event as CustomEvent<{ state: string }>).detail?.state === "failed") fail();
  };

  const dismiss = (): void => {
    if (settled) return;
    settled = true;
    globalThis.removeEventListener("doroti-first-frame", dismiss);
    globalThis.removeEventListener("doroti-runtime-state", runtimeState);
    app?.removeAttribute("aria-busy");
    splash.dataset.dorotiSplashState = "ready";
    splash.setAttribute("aria-hidden", "true");
    const remove = (): void => {
      splash.removeEventListener("transitionend", onTransitionEnd);
      retry.removeEventListener("click", reload);
      clearTimeout(timeout);
      splash.remove();
    };
    const onTransitionEnd = (event: TransitionEvent): void => {
      if (event.target === splash && event.propertyName === "opacity") remove();
    };
    // Reduced motion and background tabs may not emit transitionend.
    const timeout = setTimeout(remove, 250);
    if (matchMedia("(prefers-reduced-motion: reduce)").matches) remove();
    else splash.addEventListener("transitionend", onTransitionEnd);
  };
  // Runtime readiness precedes the first frame. A terminal worker failure in
  // that gap must reach the splash even after the bootstrap promise resolves.
  globalThis.addEventListener("doroti-runtime-state", runtimeState);

  return {
    complete() {
      if (settled) return;
      // Engine readiness can precede its first canvas commit. Keep the splash
      // visible until that frame, including when reduced motion skips the fade.
      if (document.getElementById("doroti-surface")?.hasAttribute("data-doroti-front-logical-width")) dismiss();
      else globalThis.addEventListener("doroti-first-frame", dismiss, { once: true });
    },
    fail,
  };
}

/** Use the HTML's static splash; rebuild its children if they are incomplete. */
function adoptSplash(splash: HTMLElement): SplashParts {
  splash.classList.add("doroti-splash");
  const status = splash.querySelector<HTMLElement>("[data-doroti-splash-status]");
  const retry = splash.querySelector<HTMLButtonElement>("button[data-doroti-splash-retry]");
  if (status && retry) return { splash, status, retry };
  const created = createSplash();
  splash.replaceChildren(...created.splash.childNodes);
  return { splash, status: created.status, retry: created.retry };
}

/** The markup that index.html may also carry statically; keep the two in step. */
function createSplash(): SplashParts {
  const splash = document.createElement("div");
  splash.id = "doroti-splash";
  splash.className = "doroti-splash";

  const icon = document.createElement("img");
  icon.className = "doroti-splash__icon";
  icon.src = new URL("./doroti-symbol-color.svg", import.meta.url).href;
  icon.width = icon.height = 112;
  icon.alt = "";
  icon.draggable = false;

  const name = document.createElement("p");
  name.className = "doroti-splash__name";
  name.textContent = "Doroti";

  const progress = document.createElement("div");
  progress.className = "doroti-splash__progress";
  progress.setAttribute("aria-hidden", "true");

  const status = document.createElement("p");
  status.className = "doroti-splash__status";
  status.dataset.dorotiSplashStatus = "";
  status.setAttribute("role", "status");
  status.setAttribute("aria-atomic", "true");
  status.textContent = "Loading…";

  const retry = document.createElement("button");
  retry.className = "doroti-splash__retry";
  retry.dataset.dorotiSplashRetry = "";
  retry.type = "button";
  retry.hidden = true;
  retry.textContent = "Try again";

  splash.append(icon, name, progress, status, retry);
  return { splash, status, retry };
}
