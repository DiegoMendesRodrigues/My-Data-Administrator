# Welcome to My Data Administrator {#introducao}

My Data Administrator is a desktop application for working with databases. With it you connect to a database, explore the tables, write and execute SQL commands, change data, import and export files, draw the diagram of the tables, monitor the server and much more.

The application is open source (Apache 2.0 license) and runs on Windows 11 and on Linux (Debian, MX Linux, Ubuntu, Linux Mint, Pop!_OS, Zorin OS and Fedora). It works only on your computer: there is no central server and no mandatory account.

This manual is for people who have never used the application.

## The manual window {#janela-manual}
<!-- covers: userManual -->

Open the manual in **Help** › **User manual** ({key:userManual}). It appears in its own window, in the language of the interface.

- On the left, **Contents** lists chapters and sections. Click an item to go to it.
- The **Search the manual (Ctrl+F)** field, at the bottom, searches the whole manual, ignoring case and accents. Use **Previous** and **Next** (or F3) to go through the matches.
- Highlighted link texts take you to another section.
- **Close** closes the window.

## How to read this manual {#como-ler}

- Names of menus, buttons and options appear in bold, such as **File** › **Preferences**.
- The keys shown are those configured in your application. If you change a shortcut, the manual shows the new key.
- The examples use a SQLite demo database, described below.
- Not every function exists in every database. What your database does not offer is disabled, hidden or explained on screen. The [appendix](#apendice) summarizes what each database allows.

## First steps {#primeiros-passos}

1. Open the application. The window opens maximized, with the central area empty.
2. Create a connection in **Database** › **New connection…**. See [Connections](#conexoes).
3. In the **Connections** panel, on the left, expand the connection to see the database objects.
4. Open a SQL editor and execute a command. See [SQL editor](#editor-sql).

## The demo database {#banco-demo}

The examples use a small database of a fictitious store, with these tables:

- `customers` (id, name, city, created_on)
- `products` (id, name, price, stock)
- `orders` (id, customer_id, order_date, total)
- `order_items` (order_id, product_id, quantity, price)

There is also the view `vw_orders_by_customer` and two indexes. The complete script is in the file `demo.sql`, which comes with this manual.

To create the database:

1. Use **Database** › **New SQLite database…** and choose where to save the file.
2. Save the connection that the application opens for the new database, with any name you like (for example, Store).
3. Open a SQL editor on that connection, paste the contents of `demo.sql` and execute the whole script with {key:executeScript}.
4. Refresh the tree to see the tables.
