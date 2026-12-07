# Gestaltung der PuT‑4-Steckwerkbank

Die Steckwerkbank verwendet die Geräteansicht der PuT-3-Anwendung und dieselbe WPF-Ressourcendatei. Segoe UI trägt Navigation und Einstellungen. Anschlussnamen auf der Werkfläche verwenden Consolas. Die blaugraue Arbeitsmatte und die orthografische Kamera passen die drei Blender-Gerätebilder zueinander an.

| Rolle | Farbe |
| --- | --- |
| Fensterfläche | `#F2F5F5` |
| Oberfläche | `#FFFFFF` |
| Text | `#172C39` |
| Sekundärtext | `#526774` |
| Fokus auf Werkfläche | `#FFCF83` |
| Fokus in Einstellungen | `#166275` |
| Betrieb | `#1C654C` |
| Warnung | `#9A3E27` |

Bei breiten Fenstern scrollen Werkfläche und Seitenleiste separat. Bei schmalen Fenstern stehen sie untereinander. Die Kopfzeile bietet Direktzugriff auf myDAQ/Adapter, First Step und COM. Eine Anschlusswahl bleibt beim Wechsel erhalten. Der zentrale Zustand steuert Kabelfarben, Geräte-LEDs und Anzeigen. Tastaturfokus, Anschlussnamen und Statusmeldungen sind zusätzlich als WPF-Steuerelemente vorhanden.

Die First-Step-Leiterplatte orientiert sich am Bestückungsplan und an den vier Laborfotos. Die Blender-Szene enthält Körper, Stifte, Buchsen und Beschriftungen als Geometrie. Der Render schreibt das Gerätebild und die projizierten Anschlusskoordinaten im selben Lauf. Die sichtbaren virtuellen Abgriffe an X5 und X8 machen die Pins an den Seitenanschlüssen in der Aufsicht bedienbar.
