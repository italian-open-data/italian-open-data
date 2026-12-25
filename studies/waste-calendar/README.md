# Study: where is the waste calendar of a municipality?

The waste collection calendar (B03) has no single place. ARERA obliges whoever runs the service to publish it on its own
site ([TITR, art. 3.1 d](https://www.arera.it/fileadmin/allegati/docs/19/444-19titr.pdf)), but the register that says who runs it in each
municipality (ATRIF) is open only to the operators themselves. This study measures how often a program can get there from the
municipality's home page, before anything is built.

- **Sample** (`sample.json`): 100 municipalities, the shares of region and size as in Italy, drawn at random (fixed seed) among
  the 5,800 whose home page opened at the last survey. About 2,070 sites are closed or did not answer: for them only the operator's
  site can help, so the study also notes which operators the municipalities point to.
- **How** (`Program.cs`): from the home page it follows only links that speak of waste, at most 8 pages for each municipality
  and 2 of them on the operator's site, with the program's usual manners (robots.txt, one request every 2 seconds for each site, 3 at once
  for each supplier). Files are never downloaded and the albo pretorio is never opened.
- **What it keeps:** for each municipality the address found, whether it is on its own site or elsewhere, format and year.

```bash
dotnet run -c Release --project studies/waste-calendar -- studies/waste-calendar/sample.json results.json
```

The sample was made with `python3 sample.py <database> sample.json`.
