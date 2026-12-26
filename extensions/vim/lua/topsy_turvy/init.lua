-- Neovim integration for Topsy Turvy.
--
-- Registers `operetta incantation` with the built-in LSP client.
--
-- Options may be passed to `setup()` or set as vim.g variables:
--   cli_path    / vim.g.topsy_turvy_cli_path     Absolute path to the operetta executable.
--   admit_paths / vim.g.topsy_turvy_admit_paths  External .NET assemblies passed to the --admit flag.
--   disable_lsp / vim.g.topsy_turvy_lsp_disable  Skip language server registration.

local M = {}

---@class topsy_turvy.Options
---@field cli_path? string Absolute path to the operetta executable.
---@field admit_paths? string[] External .NET assemblies passed to the --admit flag.
---@field disable_lsp? boolean A value indicating whether to skip Language Server registration.

local options = {}
local started = false
local warned = false

local plugin_root = vim.fn.fnamemodify(debug.getinfo(1, 'S').source:sub(2), ':p:h:h:h')

--- Reads a setting, preferring values given to `setup()` over `vim.g.topsy_turvy_*`.
---@param name string The option name without the `topsy_turvy_` prefix.
---@return any value The option value, or nil when unset.
local function option(name)
  if options[name] ~= nil then
    return options[name]
  end

  return vim.g['topsy_turvy_' .. name]
end

--- Finds the operetta executable from the setting, `$PATH` or the repository Debug build.
---@return string|nil path The executable path, or nil when none is found.
function M.cli_path()
  local configured = option('cli_path')
  if configured and configured ~= '' then
    return configured
  end

  local on_path = vim.fn.exepath('operetta')
  if on_path ~= '' then
    return on_path
  end

  local binary = vim.fn.has('win32') == 1 and 'operetta.exe' or 'operetta'
  local dev_build = vim.fs.normalize(vim.fs.joinpath(
    plugin_root, '..', '..', 'operetta', 'BWHazel.TopsyTurvy.Cli', 'bin', 'Debug', 'net11.0', binary))

  if vim.fn.executable(dev_build) == 1 then
    return dev_build
  end

  return nil
end

--- Builds the command used to start the Language Server.
---
--- Adds one `--admit` argument for each entry in `admit_paths`.
---@return string[]|nil command The command and its arguments, or nil when the CLI cannot be found.
function M.command()
  local cli = M.cli_path()
  if not cli then
    return nil
  end

  local command = { cli, 'incantation' }
  for _, assembly in ipairs(option('admit_paths') or {}) do
    vim.list_extend(command, { '--admit', assembly })
  end

  return command
end

--- Tells the user once per session that operetta could not be found.
local function warn_missing()
  if warned then
    return
  end

  warned = true
  vim.notify(
    'topsy-turvy: operetta not found. Put it on $PATH or set vim.g.topsy_turvy_cli_path.',
    vim.log.levels.WARN)
end

--- Finds the project root for a file.
---@param path string The path of the file being edited.
---@return string root The directory containing the nearest `.git`, or the file's directory.
local function find_root(path)
  local found = vim.fs.find('.git', { path = path, upward = true })[1]
  return found and vim.fs.dirname(found) or vim.fs.dirname(path)
end

--- Links the semantic-token group for `CONSERVATIVE` constants to `Constant`.
local function link_highlights()
  -- The server marks CONSERVATIVE variables with the readonly modifier.
  vim.api.nvim_set_hl(0, '@lsp.typemod.variable.readonly', { link = 'Constant', default = true })
end

--- Registers the Language Server and enables it for `.topsy` buffers.
---
--- Safe to call more than once, and does nothing when the LSP is disabled.
--- Uses `vim.lsp.config` on Neovim 0.11 or later, otherwise a `FileType` autocommand.
function M.enable()
  if started or option('lsp_disable') or option('disable_lsp') then
    return
  end

  started = true
  link_highlights()

  if vim.lsp.config and vim.lsp.enable then
    -- Neovim 0.11+. The command is resolved lazily so a late `vim.g` assignment still applies.
    vim.lsp.config('topsy_turvy', {
      cmd = function(dispatchers, config)
        local command = M.command()
        if not command then
          warn_missing()
          error('operetta not found')
        end

        return vim.lsp.rpc.start(command, dispatchers, { cwd = config.root_dir })
      end,
      filetypes = { 'topsy' },
      root_markers = { '.git' },
      workspace_required = false,
    })

    vim.lsp.enable('topsy_turvy')
    return
  end

  -- Neovim 0.8 to 0.10.
  vim.api.nvim_create_autocmd('FileType', {
    group = vim.api.nvim_create_augroup('topsy_turvy_lsp', { clear = true }),
    pattern = 'topsy',
    callback = function(args)
      local command = M.command()
      if not command then
        warn_missing()
        return
      end

      vim.lsp.start({
        name = 'topsy_turvy',
        cmd = command,
        root_dir = find_root(vim.api.nvim_buf_get_name(args.buf)),
      })
    end,
  })
end

--- Applies explicit configuration and starts the Language Server.
---@param user_options? topsy_turvy.Options Settings that take priority over `vim.g` values.
function M.setup(user_options)
  options = vim.tbl_extend('force', options, user_options or {})
  M.enable()
end

--- Starts the Language Server with the current settings.
---
--- Called by `plugin/topsy_turvy.vim` on `VimEnter`.
function M.autostart()
  M.enable()
end

return M
