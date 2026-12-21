/// <reference types="doroti-loader" />
import { startDoroti } from "./_content/Doroti.Host.Web/doroti.loader.js";

await startDoroti({
  splash: true, // false disables the loading screen; also delete #doroti-splash from index.html.
  configure(context) { context.executionMode = "auto"; },
  onStage(stage) { document.documentElement.dataset.dorotiBootstrapStage = stage; },
  onError(error) { document.documentElement.dataset.dorotiBootstrapError = String(error); },
});
