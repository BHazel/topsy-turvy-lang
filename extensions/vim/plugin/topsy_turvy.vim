" Topsy Turvy language support.
" Starts the Language Server integration.
"
" Options (all optional):
"   g:topsy_turvy_cli_path      Absolute path to the operetta executable.
"   g:topsy_turvy_admit_paths   List of external .NET assemblies passed to the --admit flag.
"   g:topsy_turvy_lsp_disable   Set to 1 to skip Language Server registration.

if exists('g:loaded_topsy_turvy')
  finish
endif

let g:loaded_topsy_turvy = 1

" Starts the Language Server integration for the running editor.
"
" Registration waits for VimEnter so that LSP plugins and the user's vimrc
" have loaded.
function! s:Start() abort
  if has('nvim')
    lua require('topsy_turvy').autostart()
  else
    call topsy_turvy#lsp#setup()
  endif
endfunction

if v:vim_did_enter
  call s:Start()
else
  augroup topsy_turvy_lsp
    autocmd!
    autocmd VimEnter * call s:Start()
  augroup END
endif
