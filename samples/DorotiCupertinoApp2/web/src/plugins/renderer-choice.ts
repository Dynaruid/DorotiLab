/**
 * Open the page again with another renderer. Only the URL of that load carries the choice, so
 * the app returns to its default renderer when it is opened anew or reloaded.
 */
export function choose(message: { payloadBase64: string }): void {
  const renderer: unknown = JSON.parse(atob(message.payloadBase64));
  if (typeof renderer !== "string") throw new TypeError("The renderer choice must be a JSON string.");
  const url = new URL(location.href);
  if (renderer === "auto") url.searchParams.delete("dorotiRenderer");
  else url.searchParams.set("dorotiRenderer", renderer);
  location.assign(url);
}
