/// <reference types="doroti-loader" />

import {
  startDoroti,
  type DorotiBootstrapContext,
} from "./_content/Doroti.Host.Web/doroti.loader.js";

await startDoroti({
  splash: true, // false disables the loading screen; also delete #doroti-splash from index.html.
  configure(context: DorotiBootstrapContext) {
    context.executionMode = "auto";
  },
  onStage(stage, context) {
    document.documentElement.dataset.dorotiBootstrapStage = stage;
    // The Settings tab offers only the renderers that the selected runtime can start.
    if (context.execution)
      document.documentElement.dataset.dorotiBootstrapRenderers = context.execution.renderers.join(",");
    const history = document.documentElement.dataset.dorotiBootstrapStages;
    document.documentElement.dataset.dorotiBootstrapStages = history ? `${history},${stage}` : stage;
  },
  onError(error) {
    document.documentElement.dataset.dorotiBootstrapError = String(error);
  },
});
