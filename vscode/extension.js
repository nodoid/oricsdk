const vscode = require('vscode');
const fs = require('fs');
const path = require('path');

/** Returns the workspace folder to work in, or undefined when none is open. */
function currentFolder() {
    const folders = vscode.workspace.workspaceFolders;
    if (!folders || folders.length === 0) {
        vscode.window.showErrorMessage('Open an Oric project folder first.');
        return undefined;
    }

    // Prefer the folder holding the active file, so multi-root workspaces work.
    const active = vscode.window.activeTextEditor;
    if (active) {
        const owner = vscode.workspace.getWorkspaceFolder(active.document.uri);
        if (owner) {
            return owner;
        }
    }

    return folders[0];
}

/** Finds the Oric project to build: the configured one, else the first Oric.Sdk project. */
function findProject(folder) {
    const configured = vscode.workspace.getConfiguration('oric').get('projectFile');
    if (configured) {
        const candidate = path.isAbsolute(configured)
            ? configured
            : path.join(folder.uri.fsPath, configured);
        if (fs.existsSync(candidate)) {
            return candidate;
        }
        vscode.window.showWarningMessage(`oric.projectFile does not exist: ${configured}`);
    }

    const matches = [];
    const pending = [folder.uri.fsPath];

    while (pending.length > 0) {
        const directory = pending.pop();
        let entries;
        try {
            entries = fs.readdirSync(directory, { withFileTypes: true });
        } catch {
            continue;
        }

        for (const entry of entries) {
            if (entry.name === 'bin' || entry.name === 'obj' || entry.name === '.git' ||
                entry.name === 'node_modules') {
                continue;
            }

            const full = path.join(directory, entry.name);
            if (entry.isDirectory()) {
                pending.push(full);
            } else if (entry.name.endsWith('.csproj')) {
                try {
                    if (fs.readFileSync(full, 'utf8').includes('Oric.Sdk')) {
                        matches.push(full);
                    }
                } catch {
                    // Unreadable project files are simply skipped.
                }
            }
        }
    }

    if (matches.length === 1) {
        return matches[0];
    }

    if (matches.length === 0) {
        vscode.window.showErrorMessage('No project referencing Oric.Sdk was found in this folder.');
        return undefined;
    }

    return vscode.window.showQuickPick(
        matches.map(file => ({ label: path.relative(folder.uri.fsPath, file), file })),
        { placeHolder: 'Project to build' }
    ).then(picked => picked && picked.file);
}

/** Runs a command in a terminal rooted at the project folder. */
function runInTerminal(name, command, cwd, env) {
    const existing = vscode.window.terminals.find(t => t.name === name);
    if (existing) {
        existing.dispose();
    }

    const terminal = vscode.window.createTerminal({ name, cwd, env });
    terminal.show(true);
    terminal.sendText(command, true);
}

function emulatorEnvironment() {
    const emulator = vscode.workspace.getConfiguration('oric').get('emulator');
    return emulator ? { ORIC_EMULATOR: emulator } : undefined;
}

function build(folder, project) {
    const relative = path.relative(folder.uri.fsPath, project);
    runInTerminal('Oric build', `dotnet build "${relative}"`, folder.uri.fsPath, emulatorEnvironment());
}

function run(folder, project) {
    const relative = path.relative(folder.uri.fsPath, project);
    runInTerminal('Oric run', `dotnet build "${relative}" -t:Execute`, folder.uri.fsPath, emulatorEnvironment());
}

async function newProject() {
    const template = await vscode.window.showQuickPick(
        [
            { label: 'Oric 6502 Assembly', description: 'oric-app', template: 'oric-app' },
            { label: 'Oric C', description: 'oric-c', template: 'oric-c' }
        ],
        { placeHolder: 'Project template' }
    );
    if (!template) {
        return;
    }

    const machine = await vscode.window.showQuickPick(
        [
            { label: 'Oric Atmos', description: 'atmos - 48K RAM, BASIC 1.1', id: 'atmos' },
            { label: 'Oric-1', description: 'oric1 - 48K RAM, BASIC 1.0', id: 'oric1' },
            { label: 'Oric Stratos', description: 'stratos - 64K RAM, banked ROM (prototype)', id: 'stratos' },
            { label: 'Oric Telestrat', description: 'telestrat - 64K RAM, banked ROM and disk', id: 'telestrat' }
        ],
        { placeHolder: 'Target machine' }
    );
    if (!machine) {
        return;
    }

    const name = await vscode.window.showInputBox({
        prompt: 'Project name',
        value: 'OricApp',
        validateInput: value => /^[A-Za-z_][A-Za-z0-9_.]*$/.test(value)
            ? undefined
            : 'Use letters, digits and underscores, starting with a letter or underscore.'
    });
    if (!name) {
        return;
    }

    const parent = await vscode.window.showOpenDialog({
        canSelectFiles: false,
        canSelectFolders: true,
        canSelectMany: false,
        openLabel: 'Create project here'
    });
    if (!parent || parent.length === 0) {
        return;
    }

    const projectPath = path.join(parent[0].fsPath, name);
    const terminal = vscode.window.createTerminal({ name: 'Oric new project', cwd: parent[0].fsPath });
    terminal.show(true);
    terminal.sendText(
        `dotnet new ${template.template} -n "${name}" -o "${projectPath}" --target ${machine.id}`,
        true);
}

function activate(context) {
    context.subscriptions.push(
        vscode.commands.registerCommand('oric.buildTape', () => {
            const folder = currentFolder();
            if (!folder) { return; }
            const project = findProject(folder);
            if (project) { build(folder, project); }
        }),
        vscode.commands.registerCommand('oric.runTape', () => {
            const folder = currentFolder();
            if (!folder) { return; }
            const project = findProject(folder);
            if (project) { run(folder, project); }
        }),
        vscode.commands.registerCommand('oric.newProject', newProject)
    );
}

function deactivate() { }

module.exports = { activate, deactivate };
