package com.oricsdk.rider;

import org.jetbrains.annotations.NotNull;
import org.jetbrains.plugins.textmate.api.TextMateBundleProvider;

import java.net.URISyntaxException;
import java.nio.file.Path;
import java.nio.file.Paths;
import java.util.List;

/**
 * Exposes the bundled Oric 6502 TextMate grammar to the TextMate support in
 * Rider, so .s and .inc files get syntax highlighting without the user having to
 * import a bundle through Settings.
 */
public final class OricTextMateBundleProvider implements TextMateBundleProvider {

    @Override
    public @NotNull List<PluginBundle> getBundles() {
        return List.of(new PluginBundle("Oric 6502", bundlePath()));
    }

    /**
     * The bundle ships next to the jar in the plugin distribution, at
     * {@code <plugin>/textmate/Oric.tmbundle}, not inside it: the TextMate
     * support reads the grammar from disk.
     */
    private static Path bundlePath() {
        try {
            Path jar = Paths.get(OricTextMateBundleProvider.class.getProtectionDomain()
                    .getCodeSource().getLocation().toURI());
            return jar.getParent().getParent().resolve("textmate").resolve("Oric.tmbundle");
        } catch (URISyntaxException | RuntimeException e) {
            throw new IllegalStateException("Cannot locate the Oric TextMate bundle", e);
        }
    }
}
