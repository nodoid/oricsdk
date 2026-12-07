package com.oricsdk.rider;

import com.intellij.execution.ExecutionException;
import com.intellij.execution.configurations.GeneralCommandLine;
import com.intellij.execution.process.CapturingProcessHandler;
import com.intellij.execution.process.ProcessOutput;
import com.intellij.openapi.actionSystem.ActionUpdateThread;
import com.intellij.openapi.actionSystem.AnAction;
import com.intellij.openapi.actionSystem.AnActionEvent;
import com.intellij.openapi.fileChooser.FileChooserDescriptorFactory;
import com.intellij.openapi.progress.ProgressManager;
import com.intellij.openapi.project.Project;
import com.intellij.openapi.ui.ComboBox;
import com.intellij.openapi.ui.DialogWrapper;
import com.intellij.openapi.ui.Messages;
import com.intellij.openapi.ui.TextFieldWithBrowseButton;
import com.intellij.openapi.util.ThrowableComputable;
import com.intellij.ui.components.JBTextField;
import com.intellij.util.ui.FormBuilder;
import org.jetbrains.annotations.NotNull;
import org.jetbrains.annotations.Nullable;

import javax.swing.JComponent;
import javax.swing.JPanel;
import java.nio.file.Files;
import java.nio.file.Path;
import java.nio.file.Paths;

/**
 * Creates an Oric project without going through Rider's custom-template list:
 * it asks for the template, the machine and the location, then runs the same
 * {@code dotnet new ... --target ...} command the CLI uses.
 */
public final class CreateOricProjectAction extends AnAction {

    @Override
    public void actionPerformed(@NotNull AnActionEvent event) {
        OricProjectDialog dialog = new OricProjectDialog(event.getProject());
        if (dialog.showAndGet()) {
            Messages.showInfoMessage(
                    "Created " + dialog.projectDirectory(),
                    "Oric Project");
        }
    }

    @Override
    public @NotNull ActionUpdateThread getActionUpdateThread() {
        return ActionUpdateThread.BGT;
    }

    private record Template(String shortName, String label) {
        @Override
        public String toString() {
            return label;
        }
    }

    private record Target(String id, String label) {
        @Override
        public String toString() {
            return label;
        }
    }

    private static final class OricProjectDialog extends DialogWrapper {
        private final Project owner;
        private final ComboBox<Template> template = new ComboBox<>(new Template[]{
                new Template("oric-app", "Oric 6502 application (assembly)"),
                new Template("oric-c", "Oric C application")
        });
        private final ComboBox<Target> target = new ComboBox<>(new Target[]{
                new Target("atmos", "Oric Atmos (48K)"),
                new Target("oric1", "Oric-1 (48K)"),
                new Target("stratos", "Oric Stratos (64K, prototype)"),
                new Target("telestrat", "Oric Telestrat (64K)")
        });
        private final JBTextField name = new JBTextField("OricApp");
        private final TextFieldWithBrowseButton folder = new TextFieldWithBrowseButton();

        private Path projectDirectory;

        OricProjectDialog(@Nullable Project project) {
            super(project, true);
            owner = project;
            folder.setText(System.getProperty("user.home"));
            folder.addBrowseFolderListener(
                    project,
                    FileChooserDescriptorFactory.createSingleFolderDescriptor());
            setTitle("New Oric Project");
            init();
        }

        @Override
        protected @Nullable JComponent createCenterPanel() {
            return FormBuilder.createFormBuilder()
                    .addLabeledComponent("Template:", template)
                    .addLabeledComponent("Machine:", target)
                    .addLabeledComponent("Name:", name)
                    .addLabeledComponent("Folder:", folder)
                    .addComponentFillVertically(new JPanel(), 0)
                    .getPanel();
        }

        @Override
        public @Nullable JComponent getPreferredFocusedComponent() {
            return name;
        }

        @Override
        protected void doOKAction() {
            String projectName = name.getText().trim();
            if (!projectName.matches("[A-Za-z_][A-Za-z0-9_.]*")) {
                Messages.showErrorDialog(
                        "Use letters, digits, underscores and dots, starting with a letter or underscore.",
                        "Invalid project name");
                return;
            }

            Path parent = Paths.get(folder.getText().trim());
            if (!Files.isDirectory(parent)) {
                Messages.showErrorDialog("The folder does not exist: " + parent, "Invalid folder");
                return;
            }

            Template selectedTemplate = template.getItem();
            Target selectedTarget = target.getItem();
            Path directory = parent.resolve(projectName);

            String error = ProgressManager.getInstance().runProcessWithProgressSynchronously(
                    (ThrowableComputable<String, RuntimeException>) () ->
                            create(selectedTemplate, selectedTarget, projectName, parent, directory),
                    "Creating Oric project",
                    true,
                    owner);
            if (error != null) {
                Messages.showErrorDialog(error, "Oric project creation failed");
                return;
            }

            projectDirectory = directory;
            super.doOKAction();
        }

        Path projectDirectory() {
            return projectDirectory;
        }

        private static String create(
                Template template,
                Target target,
                String name,
                Path parent,
                Path directory) {
            GeneralCommandLine command = new GeneralCommandLine(
                    "dotnet", "new", template.shortName(),
                    "-n", name,
                    "-o", directory.toString(),
                    "--target", target.id());
            command.withWorkDirectory(parent.toString());

            ProcessOutput output;
            try {
                output = new CapturingProcessHandler(command).runProcess(180_000);
            } catch (ExecutionException e) {
                return "Could not run 'dotnet new': " + e.getMessage();
            }

            if (output.isTimeout()) {
                return "dotnet new timed out.";
            }

            if (output.getExitCode() != 0) {
                String stderr = output.getStderr().trim();
                return stderr.isEmpty() ? output.getStdout().trim() : stderr;
            }

            return null;
        }
    }
}
