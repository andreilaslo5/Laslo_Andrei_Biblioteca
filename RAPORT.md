# Raport proiect · Laslo-Roman Andrei-Răzvan

## 1. Întrebarea

4 · Recomandări din note vs. din descrieri (embeddings)? · măsura: precizia

## 2. Rezultatele

Programul este în `Biblioteca.Proiect` (`dotnet run`, cu Ollama pornit și modelul `embeddinggemma`).

Cum am măsurat: din `book-ratings.csv` (6.599 de evaluări, 300 de cititori) am ascuns pentru fiecare cititor 25% din evaluări (seed 42), deci 4.838 de evaluări de antrenare și 1.761 de test. Pentru fiecare cititor, fiecare metodă ordonează cărțile lui din setul de test, iar eu mă uit la primele 3: câte dintre ele au primit de fapt nota 4 sau 5. Asta e precizia@3, făcută media pe toți cititorii.

Configurațiile (diferă doar prin felul în care se calculează scorul unei cărți pentru un cititor):

* C1 (referința): MatrixFactorization pe note, rank 16, 20 de iterații (ca în aplicație).
* C2: similaritatea descrierilor. Fiecare carte primește un embedding (`embeddinggemma`) din titlu, autor, gen și descriere, iar profilul cititorului este media vectorilor cărților notate de el, ponderată cu nota minus media lui. Scorul este cosinusul dintre profil și carte.
* C3: hibrid 50/50. Pentru fiecare cititor aduc scorurile din C1 și C2 pe intervalul [0, 1] și fac media lor.

|Configurația|Rezultate|
|-|-|
|C1|precizia@3 = 0,627 · timp = 157 ms|
|C2|precizia@3 = 0,571 · timp = 33.159 ms|
|C3|precizia@3 = 0,624 · timp = 33.321 ms|

Pentru comparație, dacă aș alege 3 cărți la întâmplare, precizia ar fi în jur de 0,402.

Observație despre date: `book-descriptions.csv` nu are coloana BookId (are doar descriere și gen), deci nu se poate lega de cărțile din `book-ratings.csv`. Pentru descrieri am folosit catalogul aplicației (`books.csv`, aceleași 40 de cărți, cu ID-urile din evaluări).

## 3. Concluzia și implementarea

* Configurația aleasă: C1 (MatrixFactorization din note) · de ce: are cea mai bună precizie (0,627). Hibridul iese aproape la fel (0,624), deci descrierile nu aduc nimic în plus pe datele astea, iar C2 singur e clar mai slab (0,571), dar tot peste alegerea la întâmplare. În plus, C1 e mult mai rapid: C2 și C3 au nevoie de Ollama și de embeddings pentru toate cărțile (aproximativ 33 s la prima rulare, majoritatea încărcarea modelului). Cred că notele câștigă pentru că sunt multe evaluări pe fiecare carte (300 de cititori și doar 40 de cărți); descrierile ar ajuta probabil mai mult la cărți noi, fără note.
* Unde este implementată în aplicație: pagina „Recomandări” (`/Recommendations?readerId=5`, linkul din meniu). Fișiere: `Biblioteca/Controllers/RecommendationsController.cs`, `Biblioteca/Models/RecommendationsViewModel.cs`, `Biblioteca/Views/Recommendations/Index.cshtml`. Pagina folosește `Services/RecommendationService.cs` (MatrixFactorization), afișează metoda folosită, nu recomandă cărțile deja notate de cititor, iar pentru un cititor necunoscut (de ex. 999) arată cele mai populare cărți.

## 4. Folosirea AI

* Instrumente folosite: Claude (asistent AI)
* La ce pași: la scrierea codului pentru experiment și pentru pagina „Recomandări”, la rularea testelor și la redactarea raportului. Rezultatele din tabel sunt cele afișate de program.
