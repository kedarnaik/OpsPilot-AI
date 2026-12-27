# Contributing

Bug reports, questions and small fixes are welcome. For anything larger, please open an issue first so we can agree the approach.

1. Follow the setup steps in the [README](README.md).
2. Keep each pull request to one change, and add a test when behaviour changes.
3. Run the checks below before opening it.

```
dotnet build
dotnet test
cd python-ai
python -m pytest
```

Use synthetic data only. No Ollama model or live openTCS system is needed for the tests. Contributions are accepted under the [MIT licence](LICENSE).
