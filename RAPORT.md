# Proiect - recomandări din note vs. descrieri

## 1. Întrebarea

**Întrebarea 4:** Recomandări din note vs. din descrieri (embeddings)?

## 2. Rezultatele

Relevante sunt evaluările cu nota **4 sau 5**. Evaluările au fost împărțite cu seed 1 în 80% pentru antrenare și 20% pentru evaluare. Precision@5 a fost calculată pentru fiecare cititor și apoi mediată pentru cei 300 de cititori evaluați. Clasamentul se face între cărțile din setul de test al fiecărui cititor.

| Configurație | Metodă | Precision@5 |
|---|---|---:|
| C1 | MatrixFactorization din note; rank 16, 20 iterații | 34,3% |
| C2 | Similaritatea embedding-urilor descrierilor cărților apreciate | 31,9% |
| C3 | Hibrid: media scorurilor C1 și C2 normalizate 50/50 | 33,5% |

Evaluarea a folosit 6.602 evaluări din baza de date și 300 de cititori.

**Notă despre date:** fișierul `book-descriptions.csv` furnizat are coloanele `Description` și `Genre`, dar nu conține `BookId` sau titlu. Prin urmare, descrierile din acel fișier nu se pot asocia în mod sigur cu evaluările. Codul folosește descrierile din catalogul aplicației, unde cărțile au ID-uri care se potrivesc cu evaluările.

## 3. Concluzia și implementarea

- **Configurația aleasă:** C1, recomandările bazate pe note.
- **De ce:** a obținut cel mai mare Precision@5: 34,3%, față de 33,5% pentru hibrid și 31,9% pentru descrieri. Avantajul față de hibrid este mic, de 0,8 puncte procentuale.
- **Implementare:** pagina `Recomandări` folosește `RecommendationsController`, care apelează `RecommendationService`. Serviciul folosește predicțiile modelului MatrixFactorization pentru a ordona cărțile necotate de cititor și are o variantă de rezervă bazată pe popularitate.
- **Fișiere principale:** `Biblioteca/Services/RecommenderTrainer.cs`, `Biblioteca/Services/RecommendationService.cs`, `Biblioteca/Controllers/RecommendationsController.cs`, `Biblioteca/Views/Recommendations/Index.cshtml`.

## 4. Folosirea AI

- **Instrument folosit:** ChatGPT, ca asistent pentru clarificarea cerințelor, sugestii și generarea unor fragmente de cod, depanare și explicații.
- **Verificare:** codul a fost compilat, iar comparația și pagina Recomandări au fost rulate în aplicație; valorile afișate au fost folosite pentru concluzie.
