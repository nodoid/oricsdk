package com.oricsdk.rider;

import com.intellij.codeInsight.template.impl.DefaultLiveTemplatesProvider;

/**
 * Registers the Oric C live templates (oricmain, oricputs, orickey) so they are
 * available in every file type, matching the Visual Studio snippets.
 */
public final class OricLiveTemplatesProvider implements DefaultLiveTemplatesProvider {

    private static final String[] TEMPLATES = {"/liveTemplates/Oric"};

    @Override
    public String[] getDefaultLiveTemplateFiles() {
        return TEMPLATES;
    }

    @Override
    public String[] getHiddenLiveTemplateFiles() {
        return null;
    }
}
