-- Demodatenbank zum Handbuch von My Data Administrator (SQLite).
-- Alle Namen und Werte sind frei erfunden.
-- Verwendung: Erstellen Sie eine neue SQLite-Datenbank, öffnen Sie darin einen Editor, fügen Sie dieses Skript ein und führen Sie das ganze Skript aus.

PRAGMA foreign_keys = ON;

DROP VIEW IF EXISTS vw_bestellungen_je_kunde;
DROP TABLE IF EXISTS bestellpositionen;
DROP TABLE IF EXISTS bestellungen;
DROP TABLE IF EXISTS produkte;
DROP TABLE IF EXISTS kunden;

CREATE TABLE kunden (
    id          INTEGER PRIMARY KEY,
    name        TEXT NOT NULL,
    stadt       TEXT NOT NULL,
    erstellt_am TEXT NOT NULL
);

CREATE TABLE produkte (
    id      INTEGER PRIMARY KEY,
    name    TEXT NOT NULL,
    preis   NUMERIC NOT NULL CHECK (preis >= 0),
    bestand INTEGER NOT NULL DEFAULT 0
);

CREATE TABLE bestellungen (
    id       INTEGER PRIMARY KEY,
    kunde_id INTEGER NOT NULL REFERENCES kunden (id),
    datum    TEXT NOT NULL,
    summe    NUMERIC NOT NULL
);

CREATE TABLE bestellpositionen (
    bestellung_id INTEGER NOT NULL REFERENCES bestellungen (id) ON DELETE CASCADE,
    produkt_id    INTEGER NOT NULL REFERENCES produkte (id),
    menge         INTEGER NOT NULL CHECK (menge > 0),
    preis         NUMERIC NOT NULL,
    PRIMARY KEY (bestellung_id, produkt_id)
);

CREATE INDEX ix_bestellungen_kunde ON bestellungen (kunde_id);
CREATE INDEX ix_positionen_produkt ON bestellpositionen (produkt_id);

INSERT INTO kunden (id, name, stadt, erstellt_am) VALUES
    (1, 'Bäckerei Sonnenblume', 'München', '2026-01-12'),
    (2, 'Markt Drei Brücken', 'Hamburg', '2026-01-28'),
    (3, 'Buchhandlung Nordwind', 'Bremen', '2026-02-03'),
    (4, 'Werkstatt Blaustein', 'Köln', '2026-02-19'),
    (5, 'Blumenladen Morgenrot', 'Leipzig', '2026-03-05'),
    (6, 'Café Nordbahnhof', 'Dresden', '2026-03-22'),
    (7, 'Schreibwaren Regenbogen', 'Stuttgart', '2026-04-10'),
    (8, 'Restaurant Hochwasser', 'Kiel', '2026-04-29'),
    (9, 'Atelier Goldfaden', 'Freiburg', '2026-05-14'),
    (10, 'Zoohandlung Treuer Freund', 'München', '2026-06-01'),
    (11, 'Eisdiele Polarstern', 'Rostock', '2026-06-18'),
    (12, 'Eisenwaren Nagelfest', 'Nürnberg', '2026-07-07'),
    (13, 'Gemüseladen am Berg', 'Kassel', '2026-07-25'),
    (14, 'Sportstudio Horizont', 'Hamburg', '2026-08-09'),
    (15, 'Druckerei Feinschnitt', 'Erfurt', '2026-08-30');

INSERT INTO produkte (id, name, preis, bestand) VALUES
    (1, 'Kugelschreiber blau', 2.50, 480),
    (2, 'Schreibheft 96 Blatt', 14.90, 210),
    (3, 'Kopierpapier A4 (Packung)', 32.00, 95),
    (4, 'Tischhefter', 27.50, 40),
    (5, 'Klebeband breit', 6.80, 150),
    (6, 'Ordnungsbox', 39.90, 62),
    (7, 'LED-Lampe 9 W', 9.90, 300),
    (8, 'Verlängerungskabel 3 m', 24.00, 75),
    (9, 'Thermosflasche 1 L', 79.90, 28),
    (10, 'Trinkglas 300 ml', 5.50, 360),
    (11, 'Mehrzwecktuch', 4.20, 220),
    (12, 'Spülmittel 500 ml', 3.10, 400),
    (13, 'Taschenrechner', 19.90, 55),
    (14, 'Schulrucksack', 119.00, 18),
    (15, 'Whiteboard 60x40', 68.00, 12);

INSERT INTO bestellungen (id, kunde_id, datum, summe) VALUES
    (1, 1, '2026-09-01', 57.50),
    (2, 3, '2026-09-02', 213.00),
    (3, 2, '2026-09-04', 86.00),
    (4, 7, '2026-09-08', 99.40),
    (5, 4, '2026-09-11', 103.00),
    (6, 1, '2026-09-15', 62.00),
    (7, 8, '2026-09-19', 249.70),
    (8, 5, '2026-09-23', 79.80),
    (9, 6, '2026-10-02', 184.80),
    (10, 10, '2026-10-06', 119.00),
    (11, 9, '2026-10-10', 136.00),
    (12, 12, '2026-10-15', 147.00),
    (13, 3, '2026-10-21', 128.00),
    (14, 11, '2026-10-28', 66.00),
    (15, 13, '2026-11-03', 59.00),
    (16, 14, '2026-11-09', 159.80),
    (17, 2, '2026-11-14', 74.50),
    (18, 15, '2026-11-20', 204.00),
    (19, 7, '2026-11-27', 39.80),
    (20, 1, '2026-12-05', 118.80);

INSERT INTO bestellpositionen (bestellung_id, produkt_id, menge, preis) VALUES
    (1, 1, 11, 2.50), (1, 2, 2, 15.00),
    (2, 3, 5, 32.00), (2, 1, 10, 2.50), (2, 4, 1, 28.00),
    (3, 7, 5, 10.00), (3, 8, 1, 36.00),
    (4, 2, 4, 14.90), (4, 6, 1, 39.80),
    (5, 4, 2, 27.50), (5, 8, 2, 24.00),
    (6, 12, 20, 3.10),
    (7, 9, 3, 79.90), (7, 11, 2, 5.00),
    (8, 6, 2, 39.90),
    (9, 9, 2, 79.90), (9, 10, 4, 6.25),
    (10, 14, 1, 119.00),
    (11, 15, 2, 68.00),
    (12, 3, 3, 32.00), (12, 5, 5, 6.80), (12, 13, 1, 17.00),
    (13, 3, 4, 32.00),
    (14, 10, 12, 5.50),
    (15, 7, 4, 9.90), (15, 13, 1, 19.40),
    (16, 9, 2, 79.90),
    (17, 2, 5, 14.90),
    (18, 15, 3, 68.00),
    (19, 13, 2, 19.90),
    (20, 7, 12, 9.90);

-- Die Summe jeder Bestellung ist die Summe ihrer Positionen.
UPDATE bestellungen
   SET summe = (SELECT ROUND(SUM(p.menge * p.preis), 2) FROM bestellpositionen p WHERE p.bestellung_id = bestellungen.id);

CREATE VIEW vw_bestellungen_je_kunde AS
SELECT k.id AS kunde_id,
       k.name AS kunde,
       k.stadt,
       COUNT(b.id) AS bestellungen,
       COALESCE(SUM(b.summe), 0) AS summe
  FROM kunden k
  LEFT JOIN bestellungen b ON b.kunde_id = k.id
 GROUP BY k.id, k.name, k.stadt;
