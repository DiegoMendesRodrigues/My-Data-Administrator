-- Base de démonstration du manuel de My Data Administrator (SQLite).
-- Tous les noms et toutes les valeurs sont fictifs.
-- Utilisation : créez une base SQLite, ouvrez-y un éditeur, collez ce script et exécutez le script entier.

PRAGMA foreign_keys = ON;

DROP VIEW IF EXISTS vw_commandes_par_client;
DROP TABLE IF EXISTS lignes_commande;
DROP TABLE IF EXISTS commandes;
DROP TABLE IF EXISTS produits;
DROP TABLE IF EXISTS clients;

CREATE TABLE clients (
    id      INTEGER PRIMARY KEY,
    nom     TEXT NOT NULL,
    ville   TEXT NOT NULL,
    cree_le TEXT NOT NULL
);

CREATE TABLE produits (
    id    INTEGER PRIMARY KEY,
    nom   TEXT NOT NULL,
    prix  NUMERIC NOT NULL CHECK (prix >= 0),
    stock INTEGER NOT NULL DEFAULT 0
);

CREATE TABLE commandes (
    id        INTEGER PRIMARY KEY,
    client_id INTEGER NOT NULL REFERENCES clients (id),
    date      TEXT NOT NULL,
    total     NUMERIC NOT NULL
);

CREATE TABLE lignes_commande (
    commande_id INTEGER NOT NULL REFERENCES commandes (id) ON DELETE CASCADE,
    produit_id  INTEGER NOT NULL REFERENCES produits (id),
    quantite    INTEGER NOT NULL CHECK (quantite > 0),
    prix        NUMERIC NOT NULL,
    PRIMARY KEY (commande_id, produit_id)
);

CREATE INDEX ix_commandes_client ON commandes (client_id);
CREATE INDEX ix_lignes_produit ON lignes_commande (produit_id);

INSERT INTO clients (id, nom, ville, cree_le) VALUES
    (1, 'Boulangerie Tournesol', 'Lyon', '2026-01-12'),
    (2, 'Marché des Trois Ponts', 'Nantes', '2026-01-28'),
    (3, 'Librairie Vent du Sud', 'Marseille', '2026-02-03'),
    (4, 'Atelier Pierre Bleue', 'Lille', '2026-02-19'),
    (5, 'Fleuriste L''Aube', 'Dijon', '2026-03-05'),
    (6, 'Café de la Gare du Nord', 'Strasbourg', '2026-03-22'),
    (7, 'Papeterie Arc-en-Ciel', 'Toulouse', '2026-04-10'),
    (8, 'Restaurant Marée Haute', 'Brest', '2026-04-29'),
    (9, 'Atelier Fil d''Or', 'Limoges', '2026-05-14'),
    (10, 'Animalerie Ami Fidèle', 'Lyon', '2026-06-01'),
    (11, 'Glacier du Pôle', 'Nice', '2026-06-18'),
    (12, 'Quincaillerie Bon Clou', 'Reims', '2026-07-07'),
    (13, 'Primeur de la Colline', 'Annecy', '2026-07-25'),
    (14, 'Salle de sport Horizon', 'Nantes', '2026-08-09'),
    (15, 'Imprimerie Point Fin', 'Rouen', '2026-08-30');

INSERT INTO produits (id, nom, prix, stock) VALUES
    (1, 'Stylo à bille bleu', 2.50, 480),
    (2, 'Cahier 96 pages', 14.90, 210),
    (3, 'Ramette de papier A4', 32.00, 95),
    (4, 'Agrafeuse de bureau', 27.50, 40),
    (5, 'Ruban adhésif large', 6.80, 150),
    (6, 'Boîte de rangement', 39.90, 62),
    (7, 'Ampoule LED 9 W', 9.90, 300),
    (8, 'Rallonge électrique 3 m', 24.00, 75),
    (9, 'Bouteille isotherme 1 L', 79.90, 28),
    (10, 'Verre 300 ml', 5.50, 360),
    (11, 'Chiffon multi-usage', 4.20, 220),
    (12, 'Liquide vaisselle 500 ml', 3.10, 400),
    (13, 'Calculatrice de poche', 19.90, 55),
    (14, 'Sac à dos scolaire', 119.00, 18),
    (15, 'Tableau blanc 60x40', 68.00, 12);

INSERT INTO commandes (id, client_id, date, total) VALUES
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

INSERT INTO lignes_commande (commande_id, produit_id, quantite, prix) VALUES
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

-- Le total de chaque commande est la somme de ses lignes.
UPDATE commandes
   SET total = (SELECT ROUND(SUM(l.quantite * l.prix), 2) FROM lignes_commande l WHERE l.commande_id = commandes.id);

CREATE VIEW vw_commandes_par_client AS
SELECT c.id AS client_id,
       c.nom AS client,
       c.ville,
       COUNT(o.id) AS commandes,
       COALESCE(SUM(o.total), 0) AS total
  FROM clients c
  LEFT JOIN commandes o ON o.client_id = c.id
 GROUP BY c.id, c.nom, c.ville;
