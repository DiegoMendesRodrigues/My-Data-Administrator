-- My Data Administrator manual demo database (SQLite).
-- All names and values are fictitious.
-- Usage: create a new SQLite database, open an editor on it, paste this script and execute the whole script.

PRAGMA foreign_keys = ON;

DROP VIEW IF EXISTS vw_orders_by_customer;
DROP TABLE IF EXISTS order_items;
DROP TABLE IF EXISTS orders;
DROP TABLE IF EXISTS products;
DROP TABLE IF EXISTS customers;

CREATE TABLE customers (
    id         INTEGER PRIMARY KEY,
    name       TEXT NOT NULL,
    city       TEXT NOT NULL,
    created_on TEXT NOT NULL
);

CREATE TABLE products (
    id    INTEGER PRIMARY KEY,
    name  TEXT NOT NULL,
    price NUMERIC NOT NULL CHECK (price >= 0),
    stock INTEGER NOT NULL DEFAULT 0
);

CREATE TABLE orders (
    id          INTEGER PRIMARY KEY,
    customer_id INTEGER NOT NULL REFERENCES customers (id),
    order_date  TEXT NOT NULL,
    total       NUMERIC NOT NULL
);

CREATE TABLE order_items (
    order_id   INTEGER NOT NULL REFERENCES orders (id) ON DELETE CASCADE,
    product_id INTEGER NOT NULL REFERENCES products (id),
    quantity   INTEGER NOT NULL CHECK (quantity > 0),
    price      NUMERIC NOT NULL,
    PRIMARY KEY (order_id, product_id)
);

CREATE INDEX ix_orders_customer ON orders (customer_id);
CREATE INDEX ix_items_product ON order_items (product_id);

INSERT INTO customers (id, name, city, created_on) VALUES
    (1, 'Sunflower Bakery', 'Bristol', '2026-01-12'),
    (2, 'Three Bridges Market', 'Leeds', '2026-01-28'),
    (3, 'South Wind Bookstore', 'Portland', '2026-02-03'),
    (4, 'Blue Stone Workshop', 'Boston', '2026-02-19'),
    (5, 'Daybreak Flower Shop', 'Cambridge', '2026-03-05'),
    (6, 'North Station Café', 'Denver', '2026-03-22'),
    (7, 'Rainbow Stationery', 'Austin', '2026-04-10'),
    (8, 'High Tide Restaurant', 'Brighton', '2026-04-29'),
    (9, 'Golden Thread Studio', 'York', '2026-05-14'),
    (10, 'Faithful Friend Pet Shop', 'Bristol', '2026-06-01'),
    (11, 'Polar Ice Cream Parlor', 'Seattle', '2026-06-18'),
    (12, 'Good Nail Hardware', 'Reading', '2026-07-07'),
    (13, 'Hillside Greengrocer', 'Oxford', '2026-07-25'),
    (14, 'Horizon Gym', 'Leeds', '2026-08-09'),
    (15, 'Fine Point Print Shop', 'Dublin', '2026-08-30');

INSERT INTO products (id, name, price, stock) VALUES
    (1, 'Blue ballpoint pen', 2.50, 480),
    (2, '96-sheet notebook', 14.90, 210),
    (3, 'Ream of A4 paper', 32.00, 95),
    (4, 'Desk stapler', 27.50, 40),
    (5, 'Wide adhesive tape', 6.80, 150),
    (6, 'Storage box', 39.90, 62),
    (7, '9 W LED bulb', 9.90, 300),
    (8, '3 m extension cord', 24.00, 75),
    (9, '1 L thermos bottle', 79.90, 28),
    (10, '300 ml drinking glass', 5.50, 360),
    (11, 'Multipurpose cloth', 4.20, 220),
    (12, '500 ml dish soap', 3.10, 400),
    (13, 'Pocket calculator', 19.90, 55),
    (14, 'School backpack', 119.00, 18),
    (15, '60x40 whiteboard', 68.00, 12);

INSERT INTO orders (id, customer_id, order_date, total) VALUES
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

INSERT INTO order_items (order_id, product_id, quantity, price) VALUES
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

-- The total of each order is the sum of its items.
UPDATE orders
   SET total = (SELECT ROUND(SUM(i.quantity * i.price), 2) FROM order_items i WHERE i.order_id = orders.id);

CREATE VIEW vw_orders_by_customer AS
SELECT c.id AS customer_id,
       c.name AS customer,
       c.city,
       COUNT(o.id) AS orders,
       COALESCE(SUM(o.total), 0) AS total
  FROM customers c
  LEFT JOIN orders o ON o.customer_id = c.id
 GROUP BY c.id, c.name, c.city;
