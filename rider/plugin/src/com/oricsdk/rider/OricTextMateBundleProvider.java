package com.oricsdk.rider;

import com.intellij.openapi.application.PathManager;
import org.jetbrains.annotations.NotNull;
import org.jetbrains.plugins.textmate.api.TextMateBundleProvider;

import java.io.IOException;
import java.nio.file.Files;
import java.nio.file.Path;
import java.nio.file.Paths;
import java.util.List;
import java.util.stream.Stream;

/**
 * Exposes the bundled Oric 6502 TextMate grammar to the TextMate support in
 * Rider, so .s and .inc files get syntax highlighting without the user having to
 * import a bundle through Settings.
 */
public final class OricTextMateBundleProvider implements TextMateBundleProvider {

    private static final String BUNDLE = "Oric.tmbundle";

    @Override
    public @NotNull List<PluginBundle> getBundles() {
        return List.of(new PluginBundle("Oric 6502", bundlePath()));
    }

    /**
     * The bundle ships next to the jar in the plugin distribution, at
     * {@code <plugin>/textmate/Oric.tmbundle}, not inside it: the TextMate
     * support reads the grammar from disk. The plugin folder is normally
     * {@code OricSDK}, but a plugin unpacked by hand can be named anything, so
     * the sibling folders are searched as a fallback.
     */
    private static Path bundlePath() {
        Path plugins = Paths.get(PathManager.getPluginsPath());
        Path expected = plugins.resolve("OricSDK").resolve("textmate").resolve(BUNDLE);
        if (Files.isDirectory(expected)) {
            return expected;
        }

        try (Stream<Path> candidates = Files.list(plugins)) {
            Path found = candidates
                    .map(dir -> dir.resolve("textmate").resolve(BUNDLE))
                    .filter(Files::isDirectory)
                    .findFirst()
                    .orElse(null);
            if (found != null) {
                return found;
            }
        } catch (IOException ignored) {
            // Fall through to the error below, which reports the path we wanted.
        }
        throw new IllegalStateException("Cannot locate the Oric TextMate bundle at " + expected);
    }
}
