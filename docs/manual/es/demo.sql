-- Base de datos de demostración del manual de My Data Administrator (SQLite).
-- Todos los nombres y valores son ficticios.
-- Uso: cree una base de datos SQLite nueva, abra un editor en ella, pegue este script y ejecute el script entero.

PRAGMA foreign_keys = ON;

DROP VIEW IF EXISTS vw_pedidos_por_cliente;
DROP TABLE IF EXISTS lineas_pedido;
DROP TABLE IF EXISTS pedidos;
DROP TABLE IF EXISTS productos;
DROP TABLE IF EXISTS clientes;

CREATE TABLE clientes (
    id        INTEGER PRIMARY KEY,
    nombre    TEXT NOT NULL,
    ciudad    TEXT NOT NULL,
    creado_en TEXT NOT NULL
);

CREATE TABLE productos (
    id          INTEGER PRIMARY KEY,
    nombre      TEXT NOT NULL,
    precio      NUMERIC NOT NULL CHECK (precio >= 0),
    existencias INTEGER NOT NULL DEFAULT 0
);

CREATE TABLE pedidos (
    id         INTEGER PRIMARY KEY,
    cliente_id INTEGER NOT NULL REFERENCES clientes (id),
    fecha      TEXT NOT NULL,
    total      NUMERIC NOT NULL
);

CREATE TABLE lineas_pedido (
    pedido_id   INTEGER NOT NULL REFERENCES pedidos (id) ON DELETE CASCADE,
    producto_id INTEGER NOT NULL REFERENCES productos (id),
    cantidad    INTEGER NOT NULL CHECK (cantidad > 0),
    precio      NUMERIC NOT NULL,
    PRIMARY KEY (pedido_id, producto_id)
);

CREATE INDEX ix_pedidos_cliente ON pedidos (cliente_id);
CREATE INDEX ix_lineas_producto ON lineas_pedido (producto_id);

INSERT INTO clientes (id, nombre, ciudad, creado_en) VALUES
    (1, 'Panadería Girasol', 'Valencia', '2026-01-12'),
    (2, 'Mercado Tres Puentes', 'Sevilla', '2026-01-28'),
    (3, 'Librería Viento Sur', 'Rosario', '2026-02-03'),
    (4, 'Taller Piedra Azul', 'Zaragoza', '2026-02-19'),
    (5, 'Floristería Alborada', 'Puebla', '2026-03-05'),
    (6, 'Café Estación Norte', 'Medellín', '2026-03-22'),
    (7, 'Papelería Arcoíris', 'Guadalajara', '2026-04-10'),
    (8, 'Restaurante Marea Alta', 'Málaga', '2026-04-29'),
    (9, 'Taller Hilo de Oro', 'Arequipa', '2026-05-14'),
    (10, 'Tienda de Mascotas Amigo Fiel', 'Valencia', '2026-06-01'),
    (11, 'Heladería Polar', 'Cartagena', '2026-06-18'),
    (12, 'Ferretería Buen Clavo', 'Córdoba', '2026-07-07'),
    (13, 'Frutería de la Sierra', 'Cuenca', '2026-07-25'),
    (14, 'Gimnasio Horizonte', 'Sevilla', '2026-08-09'),
    (15, 'Imprenta Punto Fino', 'Montevideo', '2026-08-30');

INSERT INTO productos (id, nombre, precio, existencias) VALUES
    (1, 'Bolígrafo azul', 2.50, 480),
    (2, 'Cuaderno de 96 hojas', 14.90, 210),
    (3, 'Paquete de papel A4', 32.00, 95),
    (4, 'Grapadora de mesa', 27.50, 40),
    (5, 'Cinta adhesiva ancha', 6.80, 150),
    (6, 'Caja organizadora', 39.90, 62),
    (7, 'Bombilla LED 9 W', 9.90, 300),
    (8, 'Alargador eléctrico 3 m', 24.00, 75),
    (9, 'Botella térmica 1 L', 79.90, 28),
    (10, 'Vaso de vidrio 300 ml', 5.50, 360),
    (11, 'Paño multiusos', 4.20, 220),
    (12, 'Detergente 500 ml', 3.10, 400),
    (13, 'Calculadora de bolsillo', 19.90, 55),
    (14, 'Mochila escolar', 119.00, 18),
    (15, 'Pizarra blanca 60x40', 68.00, 12);

INSERT INTO pedidos (id, cliente_id, fecha, total) VALUES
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

INSERT INTO lineas_pedido (pedido_id, producto_id, cantidad, precio) VALUES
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

-- El total de cada pedido es la suma de sus líneas.
UPDATE pedidos
   SET total = (SELECT ROUND(SUM(i.cantidad * i.precio), 2) FROM lineas_pedido i WHERE i.pedido_id = pedidos.id);

CREATE VIEW vw_pedidos_por_cliente AS
SELECT c.id AS cliente_id,
       c.nombre AS cliente,
       c.ciudad,
       COUNT(p.id) AS pedidos,
       COALESCE(SUM(p.total), 0) AS total
  FROM clientes c
  LEFT JOIN pedidos p ON p.cliente_id = c.id
 GROUP BY c.id, c.nombre, c.ciudad;
