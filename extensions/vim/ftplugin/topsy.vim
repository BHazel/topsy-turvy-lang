" Vim filetype plugin.
" Language:    Topsy Turvy

if exists('b:did_ftplugin')
  finish
endif

let b:did_ftplugin = 1

let s:save_cpo = &cpo
set cpo&vim

" Keywords such as SAUSAGE-ROLL and identifiers such as my-var contain hyphens.
setlocal iskeyword+=-
setlocal comments=s1:(ASIDE\\,\ AT\ SOME\ LENGTH:,e1:END\ OF\ ASIDE.),:ASIDE:
setlocal commentstring=ASIDE:\ %s
setlocal formatoptions-=t formatoptions+=croql
setlocal shiftwidth=2 softtabstop=2 expandtab
setlocal suffixesadd=.topsy
setlocal matchpairs-=<:>

" Indentation is defined by the language, so the formatter and the indent script agree on two-space steps.
let b:undo_ftplugin = 'setlocal iskeyword< comments< commentstring< formatoptions<'
      \ . ' shiftwidth< softtabstop< expandtab< suffixesadd< matchpairs<'

let &cpo = s:save_cpo
unlet s:save_cpo
