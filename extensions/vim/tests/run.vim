" Headless Vim smoke tests.
"
" Run from the repository root:
"   vim -Nu NONE -i NONE -es -S extensions/vim/tests/run.vim
"
" Exits non-zero and prints each failure on stderr when a check fails.

set nocompatible hidden
let s:root = fnamemodify(expand('<sfile>:p'), ':h:h')
let &runtimepath = s:root . ',' . &runtimepath
filetype plugin indent on
syntax on

let s:failures = []

" Records a failure when a value is not what the test expects.
"
" Args:
"   name: A short description of the check, used in the failure message.
"   actual: The value that was observed.
"   expected: The value the check requires.
function! s:Check(name, actual, expected) abort
  if a:actual !=# a:expected
    call add(s:failures, a:name . ': expected ' . string(a:expected) . ', got ' . string(a:actual))
  endif
endfunction

" Finds the highlight group of some text on a line.
"
" Args:
"   line_number: The line to look at.
"   text: The text to find; the group is read at its first character.
"
" Returns:
"   The syntax group name, or an empty string when the text has no group.
function! s:GroupAt(line_number, text) abort
  let l:column = stridx(getline(a:line_number), a:text) + 1
  return synIDattr(synID(a:line_number, l:column, 1), 'name')
endfunction

" Replaces the current buffer with the given lines and sets its filetype.
"
" Args:
"   lines: A list of strings, one per line.
"   filetype: The filetype to apply, such as `topsy` or `utopir`.
function! s:Open(lines, filetype) abort
  enew!
  call setline(1, a:lines)
  execute 'setfiletype ' . a:filetype
  syntax sync fromstart
endfunction

" Tests that `.topsy` and `.utopir` files are given the `topsy` and `utopir` filetypes.
execute 'edit ' . fnameescape(tempname() . '.topsy')
call s:Check('ftdetect topsy', &filetype, 'topsy')
execute 'edit ' . fnameescape(tempname() . '.utopir')
call s:Check('ftdetect utopir', &filetype, 'utopir')

" Tests that each kind of Topsy Turvy token is assigned the expected syntax group.
call s:Open([
      \ 'HARK! "A Title"',
      \ '  or, "Subtitle"',
      \ '(ASIDE, AT SOME LENGTH:',
      \ '  LEGEND: Documented.',
      \ 'END OF ASIDE.)',
      \ 'PRINCIPALS',
      \ '  PRAY WELCOME total AS A CONSERVATIVE SAUSAGE-ROLL BEING 3.5',
      \ 'THE CURTAIN RISES.',
      \ 'ASIDE: a line comment with BEHOLD in it',
      \ 'shOuLd It TrAnSpIrE thAt BOTH VERITY AND NAY',
      \ '  QUITE SO.',
      \ '    BEHOLD WOVEN OF "a~nb" AND ''x'' AND 42 IF YOU PLEASE.',
      \ '  OR, IF NOT, HARDLY EVER NAUGHT',
      \ '    total IS APPOINTED AS IT WERE 1 AS A YARN',
      \ 'SO MUCH FOR THAT.',
      \ 'SUMMON Greet WITH DISTRICT Town IF YOU PLEASE.',
      \ 'THE PROPS',
      \ 'FINALE.',
      \ ], 'topsy')
call s:Check('HARK!', s:GroupAt(1, 'HARK!'), 'topsyProgram')
call s:Check('string', s:GroupAt(1, '"A'), 'topsyString')
call s:Check('subtitle', s:GroupAt(2, 'or,'), 'topsyProgram')
call s:Check('block comment', s:GroupAt(3, '(ASIDE'), 'topsyBlockComment')
call s:Check('doc tag is plain comment', s:GroupAt(4, 'LEGEND:'), 'topsyBlockComment')
call s:Check('block comment close', s:GroupAt(5, 'END'), 'topsyBlockComment')
call s:Check('PRINCIPALS', s:GroupAt(6, 'PRINCIPALS'), 'topsySection')
call s:Check('PRAY WELCOME', s:GroupAt(7, 'PRAY'), 'topsyDeclaration')
call s:Check('hyphenated type', s:GroupAt(7, 'SAUSAGE'), 'topsyType')
call s:Check('float', s:GroupAt(7, '3.5'), 'topsyFloat')
call s:Check('identifier', s:GroupAt(7, 'total'), 'topsyIdentifier')
call s:Check('curtain', s:GroupAt(8, 'CURTAIN'), 'topsySection')
call s:Check('line comment', s:GroupAt(9, 'BEHOLD'), 'topsyLineComment')
call s:Check('mixed case keyword', s:GroupAt(10, 'TrAnSpIrE'), 'topsyConditional')
call s:Check('boolean', s:GroupAt(10, 'VERITY'), 'topsyBoolean')
call s:Check('logical operator', s:GroupAt(10, 'BOTH'), 'topsyOperator')
call s:Check('QUITE SO.', s:GroupAt(11, 'SO.'), 'topsyConditional')
call s:Check('BEHOLD', s:GroupAt(12, 'BEHOLD'), 'topsyIo')
call s:Check('WOVEN OF', s:GroupAt(12, 'OF'), 'topsyOperator')
call s:Check('string escape', s:GroupAt(12, '~n'), 'topsyEscape')
call s:Check('char literal', s:GroupAt(12, "'x'"), 'topsyChar')
call s:Check('integer', s:GroupAt(12, '42'), 'topsyNumber')
call s:Check('IF YOU PLEASE.', s:GroupAt(12, 'PLEASE'), 'topsyFunction')
call s:Check('OR, IF NOT, not subtitle', s:GroupAt(13, 'OR,'), 'topsyConditional')
call s:Check('NAUGHT', s:GroupAt(13, 'NAUGHT'), 'topsyNull')
call s:Check('IS APPOINTED', s:GroupAt(14, 'APPOINTED'), 'topsyAssignment')
call s:Check('AS IT WERE', s:GroupAt(14, 'WERE'), 'topsyCast')
call s:Check('end-if', s:GroupAt(15, 'FOR'), 'topsyConditional')
call s:Check('SUMMON', s:GroupAt(16, 'SUMMON'), 'topsyFunction')
call s:Check('function namespace', s:GroupAt(16, 'Greet'), 'topsyNamespaceName')
call s:Check('WITH DISTRICT', s:GroupAt(16, 'DISTRICT'), 'topsyNamespace')
call s:Check('THE PROPS', s:GroupAt(17, 'PROPS'), 'topsyImplicitVariable')
call s:Check('FINALE.', s:GroupAt(18, 'FINALE.'), 'topsyProgram')

" Tests that a multi-word keyword split across two lines is still highlighted as one keyword.
call s:Open(['SHOULD IT', 'TRANSPIRE THAT x'], 'topsy')
call s:Check('keyword across lines', s:GroupAt(2, 'TRANSPIRE'), 'topsyConditional')

" Tests that an unterminated string stops at the end of its line instead of colouring later lines.
call s:Open(['BEHOLD "oops', 'BEHOLD 1'], 'topsy')
call s:Check('unterminated string stops at EOL', s:GroupAt(2, 'BEHOLD'), 'topsyIo')

" Tests that the `topsy` filetype sets the comment string, shift width and keyword characters.
call s:Check('commentstring', &l:commentstring, 'ASIDE: %s')
call s:Check('shiftwidth', &l:shiftwidth, 2)
call s:Check('iskeyword has hyphen', &l:iskeyword =~# '-', 1)

" Tests that `gg=G` indents nested blocks to the same depths as the Language Server formatter.
call s:Open([
      \ 'HARK! "T"',
      \ 'PRINCIPALS',
      \ 'PRAY WELCOME n AS A PEER',
      \ 'THE CURTAIN RISES.',
      \ 'BY A LEGAL FICTION WHILST VERITY',
      \ 'SHOULD IT TRANSPIRE THAT VERITY',
      \ 'QUITE SO.',
      \ 'BEHOLD 1',
      \ 'OR, IF NOT, NAY',
      \ 'BEHOLD 2',
      \ 'OTHERWISE,',
      \ 'BEHOLD 3',
      \ 'SO MUCH FOR THAT.',
      \ 'THE TERM EXPIRES.',
      \ 'IT IS MY DUTY TO PERFORM f UNDER NO OBLIGATION',
      \ 'AND SO I FIND 1',
      \ 'MY DUTY IS DISCHARGED.',
      \ 'FINALE.',
      \ ], 'topsy')
normal! gg=G
let s:expected_indents = [0, 0, 2, 0, 0, 2, 4, 6, 4, 6, 4, 6, 2, 0, 0, 2, 0, 0]
call s:Check('indent', map(range(1, line('$')), 'indent(v:val)'), s:expected_indents)

" Tests that each kind of UtopIR token is assigned the expected syntax group.
call s:Open([
      \ '@ a comment with summon',
      \ 'duty &main term finds peer',
      \ 'welcome £x peer',
      \ 'appoint £x sum.f 1.5 %y',
      \ ], 'utopir')
call s:Check('utopir comment', s:GroupAt(1, 'summon'), 'utopirComment')
call s:Check('utopir duty', s:GroupAt(2, 'duty'), 'utopirControl')
call s:Check('utopir function ref', s:GroupAt(2, '&main'), 'utopirFunctionRef')
call s:Check('utopir type', s:GroupAt(2, 'peer'), 'utopirType')
call s:Check('utopir variable', s:GroupAt(3, '£x'), 'utopirVariable')
call s:Check('utopir float arithmetic', s:GroupAt(4, 'sum.f'), 'utopirArith')
call s:Check('utopir float literal', s:GroupAt(4, '1.5'), 'utopirFloat')
call s:Check('utopir parameter', s:GroupAt(4, '%y'), 'utopirParameter')

" Tests that no file under `examples/` ends with a comment or string region still open.
for s:file in glob(s:root . '/../../examples/**/*.topsy', 0, 1)
  execute 'silent edit ' . fnameescape(s:file)
  syntax sync fromstart
  let s:last_line = line('$')
  let s:syntax_stack = synstack(s:last_line, max([col([s:last_line, '$']) - 1, 1]))
  let s:open_regions = filter(map(s:syntax_stack, 'synIDattr(v:val, "name")'), 'v:val =~# "Comment$\\|String$"')
  " A trailing block comment that is properly closed is not on the stack at its last column.
  if !empty(s:open_regions) && getline(s:last_line) !~# 'END OF ASIDE\.)\s*$'
    call add(s:failures, 'region left open at EOF in ' . s:file . ': ' . string(s:open_regions))
  endif
endfor

if empty(s:failures)
  call writefile(['OK: all Vim checks passed'], '/dev/stdout')
  qall!
else
  call writefile(s:failures, '/dev/stderr')
  cquit
endif
