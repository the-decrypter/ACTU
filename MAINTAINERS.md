# Maintaining LMT

The legacy installer ID, namespace, file associations and data paths preserve ACTU compatibility. The current application executable is LMT.exe. Existing installations with ACTU.exe receive a compatibility copy for prior shortcuts.

For a new release align VERSION, application and assembly versions, installer version and filename, and release notes. The Windows workflow publishes a new version when VERSION changes on main. Existing tags are not overwritten.

## Optional private request form

Create a Google Apps Script project using relay.gs. Set INBOX as a private script property and deploy the web app as its owner to the intended audience. Use an organization account if personal identity must remain separate. Test from a signed-out browser before distribution. Only the public HTTPS form URL belongs in permission-url.txt beside LMT.exe or in the build root before packaging. Never commit an inbox address, private project credentials or mail tokens. The relay emails requests to the private destination. It does not automatically grant commercial permission. Review requests manually through a project address.

Run node test-relay.js for a mock delivery test. Before a public rollout add appropriate abuse controls and retention rules. No live mail is configured in the stock release.

## Export regression check

Compile package.cs alongside src/*.cs using CheckPackage as the entry point, with the framework references from smoke.ps1. Run the test executable from the repository root with the trainer venv directory and a small LMT checkpoint as arguments. It checks source bytes after export, invalid destination handling and copying a standalone GGUF. LMT writes fresh files for Ollama. Local registration keeps generated conversions in the ollama-import cache. Review those files manually if space runs low.
