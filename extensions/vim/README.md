# Topsy Turvy

Syntax highlighting, indentation and language server support for Topsy Turvy (`.topsy`), plus syntax highlighting for UtopIR (`.utopir`). One plugin directory serves both Vim and Neovim.

Topsy Turvy is an esoteric but fully functional programming language themed around the weird and wonderful world of the comic operas of Gilbert & Sullivan!  This plugin provides rich language support for it as well as basic support for its intermediate representation, UtopIR.

## Features

Rich language support for Topsy Turvy `.topsy` files including:

* Syntax highlighting.
* Language Server integration.
* Indentation.
* Comments set up for `formatoptions` and commenting plugins.

Basic language support for UtopIR `.utopir` files including:

* Syntax highlighting.

## Requirements

* App Versions:
    * Vim 9 or later.
    * Neovim 0.11 or later recommended.
* For Language Server integration:
    * Operetta CLI (see below).
    * **Vim only:** A plugin for LSP integration, e.g. [vim-lsp](https://github.com/prabirshrestha/vim-lsp) or [yegappan/lsp](https://github.com/yegappan/lsp).

Syntax highlighting and indentation still work without Language Server integration.

## Installation

The plugin is in the `extensions/vim` directory of the repository therefore the plugin manager should point at that directory, or add it to `runtimepath`.

```vim
" vimrc / init.vim (Vim or Neovim)
set runtimepath+=/path/to/topsy-turvy-lang/extensions/vim
```

```vim
" vim-plug (Vim or Neovim)
Plug '/path/to/topsy-turvy-lang/extensions/vim'
```

```lua
-- lazy.nvim (Neovim only)
{ dir = '/path/to/topsy-turvy-lang/extensions/vim', name = 'topsy-turvy' }
```

Alternatively, symlink the path into a native package directory:

```sh
# Vim
ln -s /path/to/topsy-turvy-lang/extensions/vim ~/.vim/pack/topsy/start/topsy-turvy

# Neovim
ln -s /path/to/topsy-turvy-lang/extensions/vim ~/.local/share/nvim/site/pack/topsy/start/topsy-turvy
```

## Usage

Simply open any `.topsy` or `.utopir` file.  The filetype is set, syntax highlighting and indentation apply.  For `.topsy` files only, the Language Server starts when Vim or Neovim has finished loading.

The plugin adds no commands or key mappings of its own.  Language Server features use your editor's LSP commands, such as `:LspHover` in `vim-lsp` or `vim.lsp.buf.hover()` in Neovim.  Colours are applied from your colourscheme.  The plugin links its token types to standard highlight groups which can be overridden as required.

## Configuration

The Language Server executable is found in the following order:

1. `g:topsy_turvy_cli_path`.
    * **Neovim only:** `vim.g.topsy_turvy_cli_path` or `require('topsy_turvy').setup({ cli_path = ... })` also work.
2. `operetta` on `$PATH`.
3. The `Debug` build inside this repository (`operetta/BWHazel.TopsyTurvy.Cli/bin/Debug/net11.0/operetta`).

|Configuration Option|Description|
|-|-|
|`g:topsy_turvy_cli_path`|Absolute path to the `operetta` executable.|
|`g:topsy_turvy_admit_paths`|List of external .NET assemblies, each passed as `--admit` so that `SUMMON` can call them.|
|`g:topsy_turvy_lsp_disable`|Set to `1` to skip Language Server registration.|

## Indentation Rules

`indent/topsy.vim` uses the same depth rules as the Language Server's formatter.  The formatter is the authority if the two ever differ.  Lines inside comments are left as typed.

## Development

Run the headless checks from the repository root:

```sh
vim -Nu NONE -i NONE -es -S extensions/vim/tests/run.vim
```

It prints `OK: all Vim checks passed`, or lists each failure and exits with a non-zero exit code.
