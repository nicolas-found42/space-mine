# Publish the flight manual

Edit the Markdown in [docs](https://github.com/nicolas-found42/space-mine/tree/main/docs). Keep player instructions in the manual and historical investigations in the [research archive](research/). The implementation notes describe the builds they tested.

## Preview a change

From the repository root, use Python 3.12 and a POSIX shell. Add new pages to [the navigation](../mkdocs.yml). Keep relative links pointing to the Markdown files so they work on GitHub too.

```sh
python3 -m venv .venv
. .venv/bin/activate
python -m pip install -r docs/requirements.txt
python -m mkdocs build
python -m mkdocs serve
```

Open the address printed by the server. Check the edited page and its links. Stop the server with **Ctrl+C**.

## Preserve published links

When adding headings or pages, run `UPDATE_DOC_URLS=1 python -m mkdocs build` and commit the updated `docs/urls.txt`. Keep old headings as anchors and keep a forwarding page at any moved path. A build rejects missing addresses.

## Deploy

The [Pages workflow](../.github/workflows/docs.yml) checks documentation pull requests against main. Pushes to main that touch the README, the docs tree, the site configuration or the workflow build and publish the manual. You can also run the workflow manually on main.

Check the deployment link in the workflow summary. After publication, open the changed page on [GitHub Pages](https://nicolas-found42.github.io/space-mine/) and check its navigation and search result.
