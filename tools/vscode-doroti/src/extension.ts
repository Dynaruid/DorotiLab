import * as vscode from 'vscode';
import * as path from 'node:path';
import * as fs from 'node:fs/promises';
import { randomUUID } from 'node:crypto';
import { ChildProcess } from 'node:child_process';
import { start, stop, completion } from './processes';
import { Project, Runtime, parseProject, validateName, classifyOutput, watcherExited } from './contracts';
import { registerEditing } from './editing';
import { WebBridge } from './webBridge';
import { prepareFileReload } from './fileReload';
import { DorotiSidebar, SidebarState } from './sidebar';

const exclude = '**/{bin,obj,temp,node_modules,reference,.doroti,.git}/**';
interface Session { id: string; directory: string; child: ChildProcess; runtime?: Runtime; pending?: string; timer?: NodeJS.Timeout; deadline?: number; restartRequired?: boolean; stopping?: boolean; problem?: string; bridge?: WebBridge; }
let shutdown: (() => Promise<void>) | undefined;

export function activate(context: vscode.ExtensionContext) {
    const logs = vscode.window.createOutputChannel('Doroti');
    const status = vscode.window.createStatusBarItem(vscode.StatusBarAlignment.Left, 30);
    const reload = vscode.window.createStatusBarItem(vscode.StatusBarAlignment.Left, 29);
    const slowFrames: { label: string; detail: string }[] = [];
    let project: Project | undefined;
    let target = context.workspaceState.get<string>('target');
    let session: Session | undefined;
    let busy = false;
    let operation: ChildProcess | undefined;
    let lifetime = 0;
    let sidebar: DorotiSidebar | undefined;
    const config = () => vscode.workspace.getConfiguration('doroti');
    const development = () => project?.developmentSupport.find(value => value.platform === target)?.development;

    const trusted = () => { if (!vscode.workspace.isTrusted) throw new Error('Trust this workspace before running Doroti tools.'); };
    const singleRoot = () => { if ((vscode.workspace.workspaceFolders?.length ?? 0) !== 1) throw new Error('Open one local workspace folder. Multi-root is not supported.'); };
    const showError = (e: unknown) => { logs.appendLine(String(e)); logs.show(true); void vscode.window.showErrorMessage(String(e)); };
    function display(message?: string) {
        status.text = `Doroti: ${project ? path.basename(project.root) : 'Select project'}${target ? ` / ${target}` : ''}${message ? ` · ${message}` : ''}`;
        status.command = 'doroti.selectProject'; status.show();
        const supported = !!session?.runtime?.supported && !session.restartRequired && !session.stopping;
        reload.text = session?.pending ? '$(sync~spin) Reloading' : '$(debug-restart) Hot Reload';
        reload.tooltip = supported ? 'Save pending C# edits and apply metadata updates' : 'Run a connected provider Debug session.';
        reload.command = supported && !session?.pending ? 'doroti.hotReload' : 'doroti.showLogs';
        if (session) reload.show(); else reload.hide();
        void vscode.commands.executeCommand('setContext', 'doroti.running', !!session || busy);
        void vscode.commands.executeCommand('setContext', 'doroti.reloadSupported', supported);
        void vscode.commands.executeCommand('setContext', 'doroti.reloading', !!session?.pending);
        sidebar?.update(sidebarState(message));
    }
    function sidebarState(message?: string): SidebarState {
        return { project, target, running: !!session, busy, stopping: !!session?.stopping, runtime: session?.runtime,
            pending: session?.pending, restartRequired: !!session?.restartRequired, problem: session?.problem, message };
    }
    async function cli(): Promise<string> {
        const configured = config().get<string>('cliPath');
        if (configured) { if (!path.isAbsolute(configured)) throw new Error('doroti.cliPath must be absolute.'); await fs.access(configured); return configured; }
        let directory = vscode.workspace.workspaceFolders?.[0]?.uri.fsPath;
        while (directory) {
            const candidate = path.join(directory, 'Doroti', 'eng', 'doroti.ps1');
            try { await fs.access(candidate); return candidate; } catch { /* search ancestors */ }
            const parent = path.dirname(directory); if (parent === directory) break; directory = parent;
        }
        throw new Error('Set doroti.cliPath to the repository Doroti/eng/doroti.ps1. Install PowerShell 7 and .NET 10 SDK.');
    }
    async function selectProject() {
        trusted(); singleRoot(); if (session) throw new Error('Stop the running app before changing project.');
        const candidates = await vscode.workspace.findFiles('**/doroti-workspace.json', exclude, 100);
        if (!candidates.length) throw new Error('No doroti-workspace.json found. Use Doroti: Create Project.');
        const previous = context.workspaceState.get<string>('manifest');
        const choices = candidates.map(uri => ({ label: vscode.workspace.asRelativePath(uri), uri, picked: uri.fsPath === previous }));
        const choice = choices.length === 1 ? choices[0] : await vscode.window.showQuickPick(choices, { title: 'Select Doroti project' });
        if (!choice) return;
        let output = '';
        operation = start(config().get('powerShellPath', 'pwsh'), ['-NoProfile', '-File', await cli(), 'describe', '-App', path.dirname(choice.uri.fsPath)], path.dirname(choice.uri.fsPath),
            text => { output += text; logs.append(text); }, text => logs.append(text));
        try { await completion(operation); } finally { operation = undefined; }
        project = parseProject(output);
        await context.workspaceState.update('manifest', choice.uri.fsPath);
        if (!project.developmentTargets.includes(target ?? '')) target = undefined;
        display();
    }
    async function selectTarget(requested?: unknown) {
        trusted(); if (session) throw new Error('Stop the running app before changing target.');
        if (!project) await selectProject(); if (!project) return;
        if (!project.developmentTargets.length) throw new Error('This manifest declares no provider development operations on this host.');
        const choice = typeof requested === 'string' ? requested : await vscode.window.showQuickPick(project.developmentTargets, { title: 'Select Doroti target' });
        if (choice && !project.developmentTargets.includes(choice)) throw new Error('Target is not declared by this workspace.');
        if (choice) { target = choice; await context.workspaceState.update('target', target); display(); }
    }
    async function createProject() {
        trusted(); if (session) throw new Error('Stop the running app before creating a project.');
        const name = await vscode.window.showInputBox({ title: 'Doroti project name', value: 'MyDorotiApp', validateInput: validateName });
        if (!name) return;
        const parent = await vscode.window.showOpenDialog({ title: 'Parent folder for the new project', canSelectFolders: true, canSelectFiles: false, canSelectMany: false });
        if (!parent?.length) return;
        const directory = path.join(parent[0].fsPath, name);
        try { await fs.access(directory); throw new Error(`Folder already exists: ${directory}. Choose a new name; existing files are never overwritten.`); }
        catch (error) { if ((error as NodeJS.ErrnoException).code !== 'ENOENT') throw error; }
        let canceled = false;
        try {
            await vscode.window.withProgress({ location: vscode.ProgressLocation.Notification, title: 'Creating Doroti project', cancellable: true }, async (_, token) => {
                operation = start(config().get('dotnetPath', 'dotnet'), ['new', 'doroti-app', '--name', name, '--output', directory], parent[0].fsPath, text => logs.append(text));
                const child = operation;
                const cancel = token.onCancellationRequested(() => { canceled = true; void stop(child).catch(showError); });
                if (token.isCancellationRequested) { canceled = true; void stop(child).catch(showError); }
                try { await completion(child); } finally { cancel.dispose(); operation = undefined; }
            });
        } catch (error) {
            throw new Error(`${canceled ? 'Creation canceled' : 'Creation failed'}. Inspect any partial files at ${directory}. Install .NET 10 SDK and the template with: dotnet new install <repository>/Doroti/templates/Doroti.Templates/content/doroti-app.\n${error}`);
        }
        if (!canceled) await vscode.commands.executeCommand('vscode.openFolder', vscode.Uri.file(directory));
    }
    async function endSession() {
        lifetime++;
        const current = session;
        if (current) {
            current.stopping = true; display('Stopping'); clearInterval(current.timer); await current.bridge?.close();
            if (development()?.usesStopSignal && current.child.exitCode === null && current.child.signalCode === null) {
                await fs.writeFile(path.join(current.directory, 'stop.json'), JSON.stringify({ sessionId: current.id }));
                // Apple adapters may need the provider's full 60-second budget
                // to stop the SDK watcher and its externally launched device app.
                const deadline = Date.now() + 60000;
                while (current.child.exitCode === null && current.child.signalCode === null && Date.now() < deadline)
                    await new Promise(resolve => setTimeout(resolve, 100));
            }
            await stop(current.child); if (session === current) session = undefined;
        }
        if (operation) { await stop(operation); operation = undefined; }
        display('Stopped');
    }
    async function poll(current: Session) {
        if (session !== current || current.stopping) return;
        try {
            const runtime = current.bridge ? current.bridge.runtime : JSON.parse(await fs.readFile(path.join(current.directory, 'runtime.json'), 'utf8')) as Runtime;
            if (!runtime) {
                current.runtime = undefined;
                if (current.pending) { current.pending = undefined; logs.appendLine('Hot Reload acknowledgment lost: browser disconnected.'); }
                display('Waiting for browser'); return;
            }
            if (session !== current || current.stopping || runtime.schemaVersion !== 'doroti.dev/v1' || runtime.sessionId !== current.id) return;
            if (current.runtime && current.runtime.runtimeId !== runtime.runtimeId) {
                current.pending = undefined; current.restartRequired = false; current.problem = undefined;
                logs.appendLine('Runtime restarted; widget state was reset.');
            }
            if (current.problem === 'compile-error' && runtime.status === 'applied' &&
                current.runtime?.runtimeId === runtime.runtimeId && runtime.revision > current.runtime.revision)
                current.problem = undefined;
            current.runtime = runtime;
            if (current.pending && !runtime.supported) {
                current.pending = undefined;
                logs.appendLine('Hot Reload canceled: runtime disconnected or closed.');
                display('Runtime disconnected');
            } else if (current.pending && runtime.requestId === current.pending && ['applied', 'failed'].includes(runtime.status)) {
                current.pending = undefined;
                logs.appendLine(`Hot Reload ${runtime.status}: revision ${runtime.revision}${runtime.error ? `\n${runtime.error}` : ''}`);
                display(runtime.status === 'applied' ? `Reload ${runtime.revision}` : 'Reload failed');
            } else if (current.pending && Date.now() > current.deadline!) {
                current.pending = undefined; logs.appendLine('No metadata update acknowledgment. Check compiler output; unchanged code does not produce a delta.'); display('Reload not applied');
            } else display(current.problem ?? runtime.status);
        } catch (error) { if ((error as NodeJS.ErrnoException).code !== 'ENOENT' && !(error instanceof SyntaxError)) logs.appendLine(String(error)); }
    }
    async function run() {
        trusted(); singleRoot(); if (session) throw new Error('A Doroti session is already running.');
        const generation = lifetime;
        if (!project) await selectProject(); if (!project) return;
        if (!target) await selectTarget(); if (!target) return;
        const script = await cli();
        const id = randomUUID(); const directory = path.join(project.root, '.doroti', 'dev', id);
        await fs.mkdir(directory, { recursive: true });
        if (generation !== lifetime) return;
        const bridge = development()?.transport === 'browser' ? await WebBridge.start(id) : undefined;
        if (generation !== lifetime) { await bridge?.close(); return; }
        let opened = false; let tail = ''; let frameLine = '';
        slowFrames.length = 0;
        const args = ['-NoProfile', '-File', script, 'dev', '-App', project.root, '-Platform', target, '-Configuration', 'Debug', '-SessionDirectory', directory, '-SessionId', id];
        args.push('-DotnetPath', config().get<string>('dotnetPath', 'dotnet'));
        const device = config().get<string>('device');
        if (device) args.push('-Device', device);
        const child = start(config().get('powerShellPath', 'pwsh'), args, project.root, text => {
            const lines = (frameLine + text).split(/\r?\n/);
            frameLine = (lines.pop() ?? '').slice(-256);
            for (const line of lines) {
                const frame = /doroti\.slow-frame (\d+) (\d+) (\d+) (\d+) (\d+) (-?\d+) (-?\d+)\s*$/.exec(line);
                if (!frame) continue;
                const [, id, total, queue, work, resume, paint, ack] = frame;
                const ms = (us: string) => Number(us) < 0 ? 'unmeasured' : `${(Number(us) / 1000).toFixed(2)} ms`;
                slowFrames.push({ label: `Frame ${id} · ${ms(total)}`,
                    detail: `UI queue ${ms(queue)} · UI work ${ms(work)} · resume ${ms(resume)} · paint ${ms(paint)} · paint end to present acknowledgment ${ms(ack)}` });
                if (slowFrames.length > 256) slowFrames.shift();
            }
            logs.append(text); tail = (tail + text).slice(-8192);
            if (session?.id === id && !session.stopping && development()?.transport === 'file' && watcherExited(tail)) {
                logs.appendLine('Application exited; stopping the development watcher. Use Run to launch again.');
                void endSession().catch(showError);
                return;
            }
            if (development()?.launchBrowser && !opened) {
                const url = /Now listening on:\s*(https?:\/\/[^\s]+)[\r\n]/.exec(tail)?.[1];
                if (url) { opened = true; void vscode.env.openExternal(vscode.Uri.parse(bridge ? bridge.browserUrl(url) : url)); }
            }
            const problem = classifyOutput(tail);
            if (session && session.id === id && problem) {
                session.pending = undefined; session.restartRequired = problem === 'restart-required';
                session.problem = problem;
                // dotnet watch does not read redirected stdin for console prompts.
                // Keep the old process/state alive until the explicit Restart command.
                if (session.restartRequired) logs.appendLine('Use Doroti: Restart (resets state) to apply this unsupported edit.');
                tail = ''; display(problem); logs.show(true);
            }
        }, undefined, { ...process.env, DOROTI_WINDOWS_FRAME_TIMING: '1', DOROTI_WINDOWS_SLOW_FRAME_LOG: '1' });
        const current: Session = { id, directory, child, bridge }; session = current;
        current.timer = setInterval(() => void poll(current), 300);
        void completion(child).catch(error => { if (session === current && !current.stopping) showError(error); }).finally(() => {
            clearInterval(current.timer); void current.bridge?.close(); if (session === current) { session = undefined; display('Exited'); }
        });
        logs.show(true); display('Starting Debug');
    }
    async function hotReload(save?: unknown) {
        trusted(); const current = session;
        if (!current?.runtime?.supported || current.restartRequired || current.stopping) throw new Error('Hot Reload unavailable. Run a provider Debug session with a connected runtime, or use Restart (resets state).');
        if (current.pending) return;
        const runtimeId = current.runtime.runtimeId;
        const dirty = vscode.workspace.textDocuments.filter(doc => doc.isDirty && doc.languageId === 'csharp' && project && within(project.root, doc.uri.fsPath));
        if (!dirty.length) { void vscode.window.showInformationMessage('No unsaved C# edits. Saved changes are applied by dotnet watch automatically.'); return; }
        if (save !== true && await vscode.window.showQuickPick(['Save and Hot Reload', 'Cancel'], { title: `Save ${dirty.length} modified C# file(s)?` }) !== 'Save and Hot Reload') return;
        if (session !== current || current.pending || current.stopping || current.restartRequired ||
            !current.runtime?.supported || current.runtime.runtimeId !== runtimeId) return;
        const requestId = randomUUID();
        const connected = () => session === current && !current.stopping && !!current.runtime?.supported && current.runtime.runtimeId === runtimeId;
        const active = () => connected() && current.pending === requestId && !current.restartRequired;
        current.pending = requestId; current.deadline = Date.now() + 60000; display();
        current.problem = undefined;
        try {
            if (current.bridge) await current.bridge.prepare(runtimeId, requestId);
            else {
                if (!await prepareFileReload(current.directory,
                    { schemaVersion: 'doroti.dev/v1', sessionId: current.id, runtimeId, requestId },
                    !!development()?.requiresPreparedAcknowledgment, active)) return;
            }
            if (!active()) return;
            current.deadline = Date.now() + 45000;
            for (const doc of dirty) {
                if (!connected()) return;
                if (!await doc.save()) throw new Error(`Could not save ${doc.fileName}`);
            }
        } catch (error) { current.pending = undefined; display('Reload failed'); throw error; }
    }
    const commands: Record<string, (arg?: unknown) => unknown> = {
        createProject, selectProject, selectTarget, run, hotReload, stop: endSession,
        restart: async (confirmed?: unknown) => { trusted(); if (confirmed === true || await vscode.window.showWarningMessage('Restart resets widget state, input and scroll position.', { modal: true }, 'Restart') === 'Restart') { await endSession(); await run(); } },
        inspectSlowFrame: async () => {
            if (!slowFrames.length) {
                await vscode.window.showInformationMessage('No slow Windows App SDK frames recorded in the latest Doroti run.');
                return;
            }
            const frame = await vscode.window.showQuickPick([...slowFrames].reverse(), { title: 'Inspect a slow Windows frame' });
            if (frame) { logs.appendLine(frame.label + ' · ' + frame.detail); logs.show(true); }
        },
        showLogs: () => logs.show(),
    };
    for (const [name, action] of Object.entries(commands)) context.subscriptions.push(vscode.commands.registerCommand(`doroti.${name}`, async (arg?: unknown) => {
        if (busy && !['stop', 'showLogs'].includes(name)) return;
        if (name !== 'stop' && name !== 'showLogs') { busy = true; display(); }
        try { return await action(arg); } catch (error) { showError(error); }
        finally { if (name !== 'stop' && name !== 'showLogs') busy = false; display(); }
    }));
    const editing = registerEditing(context, logs);
    sidebar = new DorotiSidebar(sidebarState(), async doc => !!await editing.contexts.get(doc));
    context.subscriptions.push(sidebar,
        vscode.commands.registerCommand('doroti.showSidebar', () => vscode.commands.executeCommand('workbench.view.extension.doroti')),
        vscode.commands.registerCommand('doroti.refreshSidebar', () => sidebar?.refresh()),
        vscode.commands.registerCommand('doroti.openSettings', () => vscode.commands.executeCommand('workbench.action.openSettings', '@ext:doroti-local.doroti')));
    context.subscriptions.push(logs, status, reload, vscode.workspace.onDidGrantWorkspaceTrust(() => display()));
    shutdown = async () => { try { await editing.assist.shutdown(); } finally { await endSession(); } }; display();
    return { editing, sidebar, getState: () => ({ project, target, running: !!session, runtime: session?.runtime, pending: session?.pending, problem: session?.problem }) };
}
function within(root: string, file: string) { const relative = path.relative(root, file); return relative !== '..' && !relative.startsWith(`..${path.sep}`) && !path.isAbsolute(relative); }
export async function deactivate() { await shutdown?.(); shutdown = undefined; }
