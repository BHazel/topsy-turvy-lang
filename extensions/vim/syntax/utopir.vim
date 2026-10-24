" Vim syntax file for UtopIR.
" Language:    UtopIR
" Maintainer:  Benedict Hazel

if exists('b:current_syntax')
  finish
endif

syntax case ignore
syntax iskeyword @,48-57,_,192-255,-,.

" Later definitions win at the same column, so general rules come first.

" Sigil-prefixed names.
syntax match utopirFunctionRef /&[A-Za-z_][A-Za-z0-9_-]*\%(\*[A-Za-z_][A-Za-z0-9_-]*\)*/
syntax match utopirLabel       /![A-Za-z_][A-Za-z0-9_-]*/
syntax match utopirParameter   /%[A-Za-z_][A-Za-z0-9_-]*/
syntax match utopirVariable    /£[A-Za-z_][A-Za-z0-9_-]*/

" Types.
syntax match utopirType /\<\%(standing\)\=\%(chancellor\|peer\|pirate\|sausageroll\)\>/
syntax match utopirType /\<\%(fathom\|foot\|decree\|stitch\|yarn\)\>/
syntax match utopirType /\<list\.\%(standing\)\=\%(chancellor\|peer\|pirate\|sausageroll\)\>/
syntax match utopirType /\<list\.\%(fathom\|foot\|decree\|stitch\|yarn\)\>/

" Functions and control flow.
syntax match utopirSignature /\<\%(term\|finds\)\>/
syntax match utopirControl   /\<\%(duty\|discharged\|summon\|sail\|sailalike\|sailunlike\|find\|summon\.find\)\>/
syntax match utopirAccess    /\<victim\.\%(yarn\|list\)\>/

" Stack, logical, comparison and bitwise operators.
syntax match utopirStack    /\<\%(prentice\|leave\)\>/
syntax match utopirLogical  /\<\%(both\|either\|hardly\)\>/
syntax match utopirCompare  /\<\%(alike\|unlike\|preadam\|lowerdeg\)\%(\.f\)\=\>/
syntax match utopirBitwise  /\<\%(chord\|harmony\|discord\|inv\|transup\|transdown\)\>/

" Arithmetic.
syntax match utopirArith /\<\%(sum\|diff\|prod\|quot\|rem\|max\|min\)\%(\.f\)\=\>/
syntax match utopirArith /\<\%(sum\|diff\)\.g\>/

" Declarations, assignment, cast and pointers.
syntax match utopirDeclaration /\<welcome\%(\.list\|\.gallerypic\)\=\>/
syntax match utopirAssignment  /\<appoint\%(\.victim\)\=\>/
syntax match utopirCast        /\<were\>/
syntax match utopirAccess      /\<\%(pictureto\|viewfrom\|viewto\)\>/

" Literals.
syntax match utopirNumber  /-\=\<[0-9]\+\>/
syntax match utopirFloat   /-\=\<[0-9]\+\.[0-9]\+\>/
syntax match utopirBoolean /\<\%(verity\|nay\)\>/
syntax match utopirNull    /\<naught\>/

syntax match  utopirEscape contained /\~[nt"~]/
syntax region utopirString start=/"/ end=/"/ oneline contains=utopirEscape
syntax match  utopirCharEscape contained /\~[nt'~]/
syntax match  utopirChar /'\%(\~[nt'~]\|[^']\)'/ contains=utopirCharEscape

syntax match utopirComment /@.*$/

highlight default link utopirFunctionRef Function
highlight default link utopirLabel       Label
highlight default link utopirParameter   Identifier
highlight default link utopirVariable    Identifier
highlight default link utopirType        Type
highlight default link utopirSignature   Keyword
highlight default link utopirControl     Statement
highlight default link utopirAccess      Keyword
highlight default link utopirStack       Keyword
highlight default link utopirLogical     Operator
highlight default link utopirCompare     Operator
highlight default link utopirBitwise     Operator
highlight default link utopirArith       Operator
highlight default link utopirDeclaration StorageClass
highlight default link utopirAssignment  Operator
highlight default link utopirCast        Operator
highlight default link utopirNumber      Number
highlight default link utopirFloat       Float
highlight default link utopirBoolean     Boolean
highlight default link utopirNull        Constant
highlight default link utopirString      String
highlight default link utopirChar        Character
highlight default link utopirEscape      SpecialChar
highlight default link utopirCharEscape  SpecialChar
highlight default link utopirComment     Comment

let b:current_syntax = 'utopir'
