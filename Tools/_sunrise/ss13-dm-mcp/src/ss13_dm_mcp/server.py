"""FastMCP stdio server entrypoint for ss13-dm-mcp."""

from __future__ import annotations

from pathlib import Path
from typing import Any

try:
    from mcp.server.mcpserver import MCPServer as FastMCP
except ImportError:
    from mcp.server.fastmcp import FastMCP

from .config import RepoConfig, load_repo_config
from .dm_index import DmIndex
from .dmi import DmiInspector

mcp = FastMCP("ss13-dm-mcp")


class ServerContext:
    """Lazy-initialized per-repo DM and DMI indices."""

    def __init__(self) -> None:
        self._config: RepoConfig | None = None
        self._dm_indices: dict[tuple[Path, str], DmIndex] = {}
        self._dmi_inspectors: dict[Path, DmiInspector] = {}

    @property
    def config(self) -> RepoConfig:
        if self._config is None:
            self._config = load_repo_config()
        return self._config

    def reset_config(self) -> None:
        self._config = None
        self._dm_indices.clear()
        self._dmi_inspectors.clear()

    def get_dm_index(self, repo: str | None = None) -> tuple[str, DmIndex]:
        name, root = self.config.resolve(repo)
        cache_key = (root, name.lower())
        idx = self._dm_indices.get(cache_key)
        if idx is None:
            idx = DmIndex(root, repo_name=name)
            self._dm_indices[cache_key] = idx
        return name, idx

    def get_dmi_inspector(self, repo: str | None = None) -> tuple[str, DmiInspector]:
        name, root = self.config.resolve(repo)
        insp = self._dmi_inspectors.get(root)
        if insp is None:
            insp = DmiInspector(root, repo_name=name)
            self._dmi_inspectors[root] = insp
        return name, insp


_CTX = ServerContext()


def _with_repo_name(result: dict[str, Any], repo_name: str) -> dict[str, Any]:
    if result.get("repo") == repo_name:
        return result
    updated = dict(result)
    updated["repo"] = repo_name
    return updated


@mcp.tool()
def dm_get_type(
    typepath: str,
    include_inherited: bool = True,
    filter_prefix: str | None = None,
    repo: str | None = None,
) -> dict[str, Any]:
    """Inspect a DM typepath: all definition locations, resolved vars, and proc/verb signatures."""
    try:
        name, idx = _CTX.get_dm_index(repo)
        return _with_repo_name(
            idx.get_type(
                typepath=typepath,
                include_inherited=include_inherited,
                filter_prefix=filter_prefix,
            ),
            name,
        )
    except ValueError as exc:
        return {"error": str(exc)}


@mcp.tool()
def dm_get_proc(
    typepath: str,
    proc_name: str,
    include_parents: bool = False,
    repo: str | None = None,
) -> dict[str, Any]:
    """Return exact source code of a DM proc/verb (and optionally parent ..() implementations)."""
    try:
        name, idx = _CTX.get_dm_index(repo)
        return _with_repo_name(
            idx.get_proc(
                typepath=typepath,
                proc_name=proc_name,
                include_parents=include_parents,
            ),
            name,
        )
    except ValueError as exc:
        return {"error": str(exc)}


@mcp.tool()
def dm_search_defines(
    query: str,
    limit: int = 30,
    repo: str | None = None,
) -> dict[str, Any]:
    """Search #define macros by name with file and line numbers."""
    try:
        name, idx = _CTX.get_dm_index(repo)
        return _with_repo_name(idx.search_defines(query=query, limit=limit), name)
    except ValueError as exc:
        return {"error": str(exc)}


@mcp.tool()
def dm_search_code(
    pattern: str,
    subpath: str | None = None,
    limit: int = 30,
    repo: str | None = None,
) -> dict[str, Any]:
    """Fast regex search across .dm files returning file:line, enclosing type/proc, and context."""
    try:
        name, idx = _CTX.get_dm_index(repo)
        return _with_repo_name(
            idx.search_code(
                pattern=pattern,
                subpath=subpath,
                limit=limit,
            ),
            name,
        )
    except ValueError as exc:
        return {"error": str(exc)}


@mcp.tool()
def dmi_inspect(
    dmi_path: str,
    state: str | None = None,
    include_frame_hashes: bool = False,
    repo: str | None = None,
) -> dict[str, Any]:
    """Inspect a BYOND .dmi spritesheet's zTXt metadata and optionally SHA256 hashes of states/frames."""
    try:
        name, insp = _CTX.get_dmi_inspector(repo)
        return _with_repo_name(
            insp.inspect(
                dmi_path=dmi_path,
                state=state,
                include_frame_hashes=include_frame_hashes,
            ),
            name,
        )
    except ValueError as exc:
        return {"error": str(exc)}


def main() -> None:
    """Run the ss13-dm-mcp server over stdio."""
    mcp.run(transport="stdio")


if __name__ == "__main__":
    main()
