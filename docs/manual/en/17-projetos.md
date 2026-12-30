# Projects, favorites, bookmarks, Git and GitHub {#projetos}

A project is a folder of yours with scripts, models and documents. The `mda-project.json` file keeps references to the connections by alias, without address, user or password.

## Create and open a project {#criar-projeto}
<!-- covers: newProject, openProject, closeProject, showProject -->

- **Project** › **New project**: enter the **Project name** and the **Project folder**. The `mda-project.json`, the `Scripts`, `Modelos` and `Documentos` folders, the `.gitignore` and the `.gitattributes` are created.
- **Project** › **Open folder as project** opens an existing folder.
- **Project** › **Close project** closes the current project.
- **Project** › **Show the Project panel** ({key:showProject}) opens the **Project** tab in the panel.

In the panel there are **New script**, **New folder**, **Open**, **Rename**, **Duplicate**, **Delete** and **Copy relative path**. Deleting a file that is not in a commit cannot be undone. **Remove from the list** forgets the project without deleting the folder.

Scripts open and can be edited even without a connection. To link the project to one of your connections, use **Add connection...** and **Set connection...**. The alias is published with the project: do not use server names. Symbolic links are not opened.

## Favorites {#favoritos}
<!-- covers: addFavorite -->

Select a table, view or collection and use **Project** › **Add to favorites** ({key:addFavorite}), or the item in the tree menu. Favorites appear in the Project panel and can be organized in folders. They stay only on this computer.

## Bookmarks {#marcadores}
<!-- covers: toggleBookmark, nextBookmark, previousBookmark -->

Bookmarks keep lines of a saved script of the project. Use **Toggle bookmark** ({key:toggleBookmark}), **Next bookmark** ({key:nextBookmark}) and **Previous bookmark** ({key:previousBookmark}), or click beside the line.

## Git {#git}
<!-- covers: pageGit, gitCommit, gitFetch, gitPull, gitPush -->

The application uses the Git installed on the computer (version 2.34 or later). If it is not found, set the **Folder of the Git program**. Open the page in **Project** › **Git** ({key:pageGit}).

- **Start a Git repository** creates a repository in the project folder.
- In **Changes**, use **Stage** or **Stage all** to move to **Staged**; **Unstage** takes them out. **Discard** loses the changes, after confirmation.
- **Differences** shows what changed and **History** the commits, with **Restore this version**.
- Write **What changed** and commit (**Project** › **Git: Commit**). **Commit and push** does both.
- **Project** › **Fetch**, **Pull** and **Push** synchronize with the remote. The remote is https or SSH, without a password in the address (**Add remote**).
- In **Branches**, create, switch, merge or delete (only the ones already merged). In conflicts, choose **Use my version** or **Use the received version**, **Mark as resolved** and **Conclude the merge**, or **Abort the merge**.

Before publishing, the application looks for passwords, credentials and data in the files and asks for confirmation; this check reduces mistakes, but does not guarantee anything. It does not force pushes or rebase, does not run hooks and never asks for your password: use Git Credential Manager or the SSH agent. If the repository configuration tells Git to run programs, Git is turned off for the project until you use **Trust the configuration** (only if you created it yourself).

## Clone a repository {#clonar}
<!-- covers: cloneRepository -->

**Project** › **Clone repository**: enter the **Repository address** and a **Destination folder**, new or empty, check the summary and click **Write files**. The repository is opened as a project.

## GitHub {#github}
<!-- covers: pageGitHub -->

**Project** › **GitHub** connects your account with a **GitHub personal access token**, kept in the system vault. The token is used only for the API: cloning and pushing use your Git or SSH credentials.

You can list and filter repositories, **Create repository**, **Rename**, save the description, change the default branch, **Make private** or **Make public**, **Archive**, **Delete repository** (by typing the full name) and **Link to the open project**. Every change asks for confirmation. **Remove account** erases the token; revoke it on the website too. This part has not yet been tested against the real GitHub.
