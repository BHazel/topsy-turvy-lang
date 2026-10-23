" Language Server integration for Vim 9 (vim-lsp and yegappan/lsp).
"
" Neovim uses lua/topsy_turvy/init.lua instead, which talks to the built-in client.
" Both resolve the server in the same order:
"   1. g:topsy_turvy_cli_path
"   2. `operetta` on $PATH
"   3. The Debug build in the repository layout.

let s:plugin_root = expand('<sfile>:p:h:h:h')

" Finds the operetta executable.
"
" Looks at g:topsy_turvy_cli_path, $PATH, then the Debug build in the
" repository layout this plugin lives in.
"
" Returns:
"   The path to the executable, or an empty string when none is found.
function! topsy_turvy#lsp#cli_path() abort
  let l:configured = get(g:, 'topsy_turvy_cli_path', '')
  if !empty(l:configured)
    return l:configured
  endif

  let l:on_path = exepath('operetta')
  if !empty(l:on_path)
    return l:on_path
  endif

  let l:binary = has('win32') ? 'operetta.exe' : 'operetta'
  let l:dev_build = simplify(join([s:plugin_root, '..', '..', 'operetta',
        \ 'BWHazel.TopsyTurvy.Cli', 'bin', 'Debug', 'net10.0', l:binary], '/'))
  return executable(l:dev_build) ? l:dev_build : ''
endfunction

" Builds the command used to start the Language Server.
"
" Adds one --admit argument for each entry in g:topsy_turvy_admit_paths.
"
" Returns:
"   The command as a list, or an empty list when the CLI is missing.
function! topsy_turvy#lsp#command() abort
  let l:cli = topsy_turvy#lsp#cli_path()
  if empty(l:cli)
    return []
  endif

  let l:command = [l:cli, 'incantation']
  for l:assembly in get(g:, 'topsy_turvy_admit_paths', [])
    call extend(l:command, ['--admit', l:assembly])
  endfor

  return l:command
endfunction

" Finds the project root for a file.
"
" Args:
"   path: The path of the file being edited.
"
" Returns:
"   The directory containing the nearest .git ancestor, or the file's
"   directory when there is none.
function! topsy_turvy#lsp#root(path) abort
  let l:directory = fnamemodify(a:path, ':p:h')
  let l:git_marker = finddir('.git', l:directory . ';')
  if empty(l:git_marker)
    let l:git_marker = findfile('.git', l:directory . ';')
  endif

  return empty(l:git_marker) ? l:directory : fnamemodify(l:git_marker, ':p:h:h')
endfunction

let s:warned = 0

" Tells the user once per session that the operetta executable could not be found.
function! s:WarnMissing() abort
  if s:warned
    return
  endif

  let s:warned = 1
  echohl WarningMsg
  echomsg 'topsy-turvy: operetta not found. Add it to $PATH or set g:topsy_turvy_cli_path.'
  echohl None
endfunction

" Registers the Language Server with whichever supported client is installed.
"
" Supports vim-lsp and yegappan/lsp, and does nothing when
" g:topsy_turvy_lsp_disable is set or neither client is loaded.
function! topsy_turvy#lsp#setup() abort
  if get(g:, 'topsy_turvy_lsp_disable', 0)
    return
  endif

  if exists('g:lsp_loaded')
    call lsp#register_server({
          \ 'name': 'topsy-turvy',
          \ 'cmd': {server_info -> topsy_turvy#lsp#command()},
          \ 'root_uri': {server_info -> lsp#utils#path_to_uri(topsy_turvy#lsp#root(lsp#utils#get_buffer_path()))},
          \ 'allowlist': ['topsy'],
          \ })
  elseif exists('*LspAddServer')
    let l:command = topsy_turvy#lsp#command()
    if empty(l:command)
      call s:WarnMissing()
      return
    endif

    call LspAddServer([{
          \ 'name': 'topsy-turvy',
          \ 'filetype': ['topsy'],
          \ 'path': l:command[0],
          \ 'args': l:command[1 :],
          \ 'syncInit': v:true,
          \ }])
  endif
endfunction
