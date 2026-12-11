# Spotify Gestures 1.0

Sterowanie muzyką gestami dłoni przez przednią kamerę Androida 11+. Aplikacja .NET 10 MAUI.

## Ważne: modele

Kod źródłowy został przeniesiony z oryginalnego projektu. Przed uruchomieniem skopiuj z oryginalnego archiwum do `Platforms/Android/Assets/` dwa modele:
- `hand_detector.gnn`
- `hand_landmarks_detector.gnn`

Zachowaj także oryginalny plik LICENCJA-MODELI.txt. Bez modeli rozpoznawanie gestów nie działa. APK nie zostało przesłane. Kompilacja nie była weryfikowana.

## Uruchomienie

Otwórz SpotifyGestures.csproj w Visual Studio z .NET 10 i MAUI dla Androida. Uruchom muzykę, otwórz aplikację, naciśnij Włącz sterowanie i zezwól na kamerę oraz powiadomienia.

## Gesty

| Gest | Akcja |
| --- | --- |
| Cztery palce wyprostowane, kciuk schowany | Odtwórz / pauza |
| L lub lustrzane L | Następny utwór |
| Wskazujący w swoje lewo | Poprzedni utwór |
| Wskazujący i środkowy razem w górę | Głośniej |
| Wskazujący i środkowy razem w dół | Ciszej |

Przytrzymaj gest około 300 ms, następnie rozluźnij dłoń. Kamera przetwarza obraz lokalnie.

Modele pochodzą z Google MediaPipe Hand Landmarker: https://developers.google.com/edge/mediapipe/solutions/vision/hand_landmarker .
