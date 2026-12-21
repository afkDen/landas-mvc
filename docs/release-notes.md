The complete solution of LANDAS, a walking navigation web app for the Philippines.

| File | What is in it |
|---|---|
| `Landas-<version>.zip` | Everything: source code, the `Landas.Tests` project, documents, all NuGet packages, the map of Metro Manila and Cebu City, and the test report. It builds and runs without internet |
| `Landas-<version>-source.zip` | The same without packages and map. The first build downloads the packages, and the map loads from the internet |

To run it, unzip, open `Landas.sln` in Visual Studio, set `Landas.Web` as the startup project and press F5. `README.md` has the steps for the terminal, and `docs/TESTING.md` explains the tests. `test-report/tests.html` shows the result of every test for this version.
