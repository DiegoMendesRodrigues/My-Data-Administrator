-- Base de dados de demonstração do manual do My Data Administrator (SQLite).
-- Todos os nomes e valores são fictícios.
-- Utilização: crie uma base de dados SQLite nova, abra um editor nela, cole este script e execute o script completo.

PRAGMA foreign_keys = ON;

DROP VIEW IF EXISTS vw_encomendas_por_cliente;
DROP TABLE IF EXISTS linhas_encomenda;
DROP TABLE IF EXISTS encomendas;
DROP TABLE IF EXISTS produtos;
DROP TABLE IF EXISTS clientes;

CREATE TABLE clientes (
    id        INTEGER PRIMARY KEY,
    nome      TEXT NOT NULL,
    cidade    TEXT NOT NULL,
    criado_em TEXT NOT NULL
);

CREATE TABLE produtos (
    id    INTEGER PRIMARY KEY,
    nome  TEXT NOT NULL,
    preco NUMERIC NOT NULL CHECK (preco >= 0),
    stock INTEGER NOT NULL DEFAULT 0
);

CREATE TABLE encomendas (
    id         INTEGER PRIMARY KEY,
    cliente_id INTEGER NOT NULL REFERENCES clientes (id),
    data       TEXT NOT NULL,
    total      NUMERIC NOT NULL
);

CREATE TABLE linhas_encomenda (
    encomenda_id INTEGER NOT NULL REFERENCES encomendas (id) ON DELETE CASCADE,
    produto_id   INTEGER NOT NULL REFERENCES produtos (id),
    quantidade   INTEGER NOT NULL CHECK (quantidade > 0),
    preco        NUMERIC NOT NULL,
    PRIMARY KEY (encomenda_id, produto_id)
);

CREATE INDEX ix_encomendas_cliente ON encomendas (cliente_id);
CREATE INDEX ix_linhas_produto ON linhas_encomenda (produto_id);

INSERT INTO clientes (id, nome, cidade, criado_em) VALUES
    (1, 'Padaria Girassol', 'Coimbra', '2026-01-12'),
    (2, 'Mercearia Três Pontes', 'Braga', '2026-01-28'),
    (3, 'Livraria Vento Sul', 'Porto', '2026-02-03'),
    (4, 'Oficina Pedra Azul', 'Aveiro', '2026-02-19'),
    (5, 'Florista Alvorada', 'Leiria', '2026-03-05'),
    (6, 'Café Estação Norte', 'Viseu', '2026-03-22'),
    (7, 'Papelaria Arco-Íris', 'Évora', '2026-04-10'),
    (8, 'Restaurante Maré Alta', 'Faro', '2026-04-29'),
    (9, 'Atelier Fio de Ouro', 'Guimarães', '2026-05-14'),
    (10, 'Loja de Animais Amigo Fiel', 'Coimbra', '2026-06-01'),
    (11, 'Gelataria Polo', 'Setúbal', '2026-06-18'),
    (12, 'Ferragens Bom Prego', 'Santarém', '2026-07-07'),
    (13, 'Frutaria da Serra', 'Sintra', '2026-07-25'),
    (14, 'Ginásio Horizonte', 'Braga', '2026-08-09'),
    (15, 'Gráfica Ponto Fino', 'Viana do Castelo', '2026-08-30');

INSERT INTO produtos (id, nome, preco, stock) VALUES
    (1, 'Esferográfica azul', 2.50, 480),
    (2, 'Caderno de 96 folhas', 14.90, 210),
    (3, 'Resma de papel A4', 32.00, 95),
    (4, 'Agrafador de secretária', 27.50, 40),
    (5, 'Fita adesiva larga', 6.80, 150),
    (6, 'Caixa organizadora', 39.90, 62),
    (7, 'Lâmpada LED 9 W', 9.90, 300),
    (8, 'Extensão elétrica 3 m', 24.00, 75),
    (9, 'Garrafa térmica 1 L', 79.90, 28),
    (10, 'Copo de vidro 300 ml', 5.50, 360),
    (11, 'Pano multiusos', 4.20, 220),
    (12, 'Detergente 500 ml', 3.10, 400),
    (13, 'Calculadora de bolso', 19.90, 55),
    (14, 'Mochila escolar', 119.00, 18),
    (15, 'Quadro branco 60x40', 68.00, 12);

INSERT INTO encomendas (id, cliente_id, data, total) VALUES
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

INSERT INTO linhas_encomenda (encomenda_id, produto_id, quantidade, preco) VALUES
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

-- O total de cada encomenda é a soma das suas linhas.
UPDATE encomendas
   SET total = (SELECT ROUND(SUM(i.quantidade * i.preco), 2) FROM linhas_encomenda i WHERE i.encomenda_id = encomendas.id);

CREATE VIEW vw_encomendas_por_cliente AS
SELECT c.id AS cliente_id,
       c.nome AS cliente,
       c.cidade,
       COUNT(p.id) AS encomendas,
       COALESCE(SUM(p.total), 0) AS total
  FROM clientes c
  LEFT JOIN encomendas p ON p.cliente_id = c.id
 GROUP BY c.id, c.nome, c.cidade;
