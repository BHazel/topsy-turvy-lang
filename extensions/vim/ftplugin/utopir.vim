" Vim filetype plugin
" Language:    UtopIR

if exists('b:did_ftplugin')
  finish
endif

let b:did_ftplugin = 1

setlocal iskeyword+=-,.
setlocal commentstring=@\ %s
setlocal comments=:@
setlocal formatoptions-=t formatoptions+=croql

let b:undo_ftplugin = 'setlocal iskeyword< commentstring< comments< formatoptions<'
