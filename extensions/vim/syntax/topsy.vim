" Vim syntax file for Topsy Turvy.
" Language:    Topsy Turvy
" Maintainer:  Benedict Hazel

if exists('b:current_syntax')
  finish
endif

syntax case ignore

" Identifiers and keywords may contain hyphens.
syntax iskeyword @,48-57,_,192-255,-

" In Vim, a pattern defined later wins when two match at the same column, so
" the general rules come first and the longer, more specific phrases last.

" Identifiers (lowest priority).
syntax match topsyIdentifier /\<[A-Za-z][A-Za-z0-9_-]*\>/

" Operators and prefix words.
syntax match topsyOperator /\<\%(AND\|BOTH\|EITHER\|OR\|ON\|WITH\|VICTIM\|ALIKE\|UNLIKE\|PRE-ADAMITE\)\>/
syntax match topsyOperator /\<\%(WOVEN\|HARDLY\)\_s\+\%(OF\|EVER\)\>/
syntax match topsyOperator /\<LOWER\_s\+DEGREE\>/
syntax match topsyOperator /\<\%(ALL\|ANY\)\_s\+OF\>/
syntax match topsyOperator /\<\%(SUM\|DIFFERENCE\|PRODUCT\|QUOTIENT\|REMAINDER\|LARGER\|SMALLER\)\_s\+OF\>/
syntax match topsyOperator /\<\%(CHORD\|HARMONY\|DISCORD\|INVERSION\)\_s\+OF\>/
syntax match topsyOperator /\<TRANSPOSITION\_s\+\%(UP\|DOWN\)\>/
syntax match topsyOperator /\<RECKONING\_s\+OF\>/
syntax match topsyOperator /\<GALLERY\_s\+PICTURE\_s\+TO\>/
syntax match topsyOperator /\<VIEW\_s\+FROM\>/
syntax match topsyOperator /\<WITH\_s\+NOTHING\>/

" Types.
syntax match topsyType /\<\%(PEER\|CHANCELLOR\|PIRATE\|SAUSAGE-ROLL\|FATHOM\|FOOT\|YARN\|STITCH\|DECREE\)\>/
syntax match topsyType /\<LITTLE\_s\+LIST\_s\+OF\>/
syntax match topsyType /\<GALLERY\_s\+PICTURE\_s\+OF\>/

" Declarations, assignment and casts.
syntax match topsyDeclaration /\<\%(BEING\|CONSERVATIVE\|LIBERAL\|STANDING\)\>/
syntax match topsyDeclaration /\<AS\_s\+A\>/
syntax match topsyDeclaration /\<PRAY\_s\+WELCOME\>/
syntax match topsyAssignment  /\<IS\_s\+APPOINTED\>/
syntax match topsyCast        /\<AS\_s\+IT\_s\+WERE\>/

" Input and output.
syntax match topsyIo /\<BEHOLD\>/
syntax match topsyIo /\<PRAY\_s\+TELL\>/
syntax match topsyIo /\<WITHOUT\_s\+CEREMONY\>/

" Import and namespaces.
syntax match topsyImport    /\<PRAY\_s\+ADMIT\>/
syntax match topsyNamespace /\<\%(TOWN\|WITH\_s\+DISTRICT\|PRAY\_s\+RECOGNISE\)\>/
syntax match topsyNamespaceName /\%(\<\%(TOWN\|WITH\_s\+DISTRICT\|PRAY\_s\+RECOGNISE\)\_s\+\)\@<=[A-Za-z][A-Za-z0-9_-]*/
syntax match topsyNamespaceName /\%(\*\)\@<=[A-Za-z][A-Za-z0-9_-]*/

" Functions.
syntax match topsyFunction /\<\%(SUMMON\|TO\_s\+FIND\|WITH\_s\+DUTY\)\>/
syntax match topsyFunction /\<IT\_s\+IS\_s\+MY\_s\+DUTY\_s\+TO\_s\+PERFORM\>/
syntax match topsyFunction /\<UNDER\_s\+THE\_s\+TERMS\_s\+OF\>/
syntax match topsyFunction /\<UNDER\_s\+NO\_s\+OBLIGATION\>/
syntax match topsyFunction /\<AND\_s\+SO\_s\+I\_s\+FIND\>/
syntax match topsyFunction /\<MY\_s\+DUTY\_s\+IS\_s\+\%(PREMATURELY\_s\+\)\=DISCHARGED\./
syntax match topsyFunction /\<IF\_s\+YOU\_s\+PLEASE\./
syntax match topsyNamespaceName /\%(\<SUMMON\_s\+\)\@<=[A-Za-z][A-Za-z0-9_-]*\ze\%(\_s\+WITH\_s\+\%(DISTRICT\|DUTY\)\>\|\*\)/

" Exceptions.
syntax match topsyException /\<THE\_s\+LAW\_s\+IS\>/
syntax match topsyException /\<A\_s\+HIDEOUS\_s\+CURSE\_s\+ON\>/
syntax match topsyException /\<WITH\_s\+THE\_s\+GREATEST\_s\+RESPECT,/
syntax match topsyException /\<WITH\_s\+GRATITUDE\>/
syntax match topsyException /\<MODIFIED\_s\+RAPTURE,\=/
syntax match topsyException /\<THAT\_s\+CONCLUDES\_s\+THE\_s\+MATTER\./

" Loops.
syntax match topsyLoop /\<\%(ASCENDING\|DESCENDING\|BY\|UNTIL\|WHILST\)\>/
syntax match topsyLoop /\<BY\_s\+A\_s\+LEGAL\_s\+FICTION\>/
syntax match topsyLoop /\<KNOWN\_s\+AS\>/
syntax match topsyLoop /\<THE\_s\+TERM\_s\+EXPIRES\./
syntax match topsyLoop /\<THAT\_s\+WILL\_s\+DO\./
syntax match topsyLoop /\<ONCE\_s\+MORE\./

" Switch.
syntax match topsySwitch /\<IN\_s\+WHICH\_s\+CAPACITY?/
syntax match topsySwitch /\<WHEN\_s\+ACTING\_s\+AS\>/
syntax match topsySwitch /\<FAILING\_s\+ALL\_s\+OF\_s\+THE\_s\+ABOVE,/
syntax match topsySwitch /\<NOTHING\_s\+COULD\_s\+BE\_s\+MORE\_s\+SATISFACTORY\./

" Conditionals and guards.
syntax match topsyConditional /\<SHOULD\_s\+IT\_s\+TRANSPIRE\_s\+THAT\>/
syntax match topsyConditional /\<QUITE\_s\+SO\./
syntax match topsyConditional /\<OR,\_s\+IF\_s\+NOT,/
syntax match topsyConditional /\<OTHERWISE,/
syntax match topsyConditional /\<SO\_s\+MUCH\_s\+FOR\_s\+THAT\./
syntax match topsyConditional /\<YEOMAN\>/
syntax match topsyConditional /\<UNDER\_s\+ORDERS\./

" Sections and programme structure.
syntax match topsySection /\<PRINCIPALS\>/
syntax match topsySection /\<THE\_s\+CURTAIN\_s\+RISES\./
syntax match topsyProgram /\<HARK!/
syntax match topsyProgram /\<FINALE\./
" The subtitle line `or,` must not swallow `OR, IF NOT,` (defined above and re-asserted below).
syntax match topsyProgram /\<OR,\%(\_s\+IF\_s\+NOT,\)\@!/

" Literals.
syntax match topsyNumber /\<[0-9]\+\>/
syntax match topsyFloat  /\<[0-9]\+\.[0-9]\+\>/
syntax match topsyBoolean /\<\%(VERITY\|NAY\)\>/
syntax match topsyNull    /\<NAUGHT\>/
syntax match topsyImplicitVariable /\<THE\_s\+PROPS\>/

syntax match  topsyEscape contained /\~[nt"~]/
syntax region topsyString start=/"/ end=/"/ oneline contains=topsyEscape
syntax match  topsyCharEscape contained /\~[nt'~]/
syntax match  topsyChar /'\%(\~[nt'~]\|[^']\)'/ contains=topsyCharEscape

" Comments (highest priority).
syntax match  topsyLineComment /\<ASIDE:.*$/
syntax region topsyBlockComment start=/(ASIDE,\_s\+AT\_s\+SOME\_s\+LENGTH:/ end=/END\_s\+OF\_s\+ASIDE\.)/

highlight default link topsyIdentifier       Identifier
highlight default link topsyOperator         Operator
highlight default link topsyType             Type
highlight default link topsyDeclaration      Keyword
highlight default link topsyAssignment       Operator
highlight default link topsyCast             Operator
highlight default link topsyIo               Function
highlight default link topsyImport           Include
highlight default link topsyNamespace        Include
highlight default link topsyNamespaceName   Structure
highlight default link topsyFunction         Keyword
highlight default link topsyException        Exception
highlight default link topsyLoop             Repeat
highlight default link topsySwitch           Conditional
highlight default link topsyConditional      Conditional
highlight default link topsySection          Statement
highlight default link topsyProgram          Statement
highlight default link topsyNumber           Number
highlight default link topsyFloat            Float
highlight default link topsyBoolean          Boolean
highlight default link topsyNull             Constant
highlight default link topsyImplicitVariable Special
highlight default link topsyString           String
highlight default link topsyChar             Character
highlight default link topsyEscape           SpecialChar
highlight default link topsyCharEscape       SpecialChar
highlight default link topsyLineComment      Comment
highlight default link topsyBlockComment     Comment

let b:current_syntax = 'topsy'
