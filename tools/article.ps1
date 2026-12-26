# Render the same README as an offline article. PowerShell 7 or newer.
[CmdletBinding()]
param()
$ErrorActionPreference='Stop'
$root=Split-Path -Parent $PSScriptRoot
foreach ($suffix in @('', '.en')) {
$html=(ConvertFrom-Markdown -Path (Join-Path $root "README$suffix.md")).Html
$html=$html.Replace('href="README.md"','href="MiniCast.html"').Replace('href="README.en.md"','href="MiniCast.en.html"')
$html=$html -replace 'https://github.com/mrtazyk94/MiniCast-SDPro/releases/download/v[0-9.]+/([^/"?]+[.](?:bin|exe|apk|txt))','downloads/$1'
$html=$html.Replace('?raw=1','').Replace('<table>','<div class="scroll"><table>').Replace('</table>','</table></div>')
$before=@'
<!doctype html>
<html lang="uk">
<meta charset="utf-8">
<meta name="viewport" content="width=device-width, initial-scale=1">
<title>MiniCast · Екран SD Pro для ПК й Android</title>
<style>
* {box-sizing:border-box}
body {margin:0;background:#f9fbfa;color:#142d32;font:17px/1.66 "Segoe UI",Arial,sans-serif}
main {max-width:1024px;margin:auto;padding:2.5em 4% 5em}
header {background:#0a3033;color:#72f7d3;font-size:14px;font-weight:700;letter-spacing:.1em;padding:1rem 4%}
header div {max-width:940px;margin:auto}
h1,h2,h3 {letter-spacing:-.03em;line-height:1.16;text-wrap:balance}
h1 {font-size:clamp(2rem,5vw,3.25rem);margin:0 0 .6em}
h1+p {font-size:1.15em;color:#39555b}
h2 {font-size:1.9em;border-top:1px solid #cdddda;padding-top:1.1em;margin-top:1.5em}
h3 {font-size:1.35em;margin-top:1.8em}
a {color:#006651;text-underline-offset:3px}
img {display:block;max-width:100%;height:auto;margin:1.7em auto;border-radius:7px;box-shadow:0 4px 22px #0f352110}
table {border-collapse:collapse;width:100%;font-size:.95em}
.scroll {overflow-x:auto} th,td {padding:.8em;border-bottom:1px solid #cededb;text-align:left;vertical-align:top;min-width:8rem}
th {background:#153d40;color:white} td {background:white} li {padding:0 0 .5em .3em}
blockquote, details {background:#e7f5ef;border-left:4px solid #008563;border-radius:4px;padding:.8em 1.1em;margin:1em 0}
blockquote p {margin:0} summary {cursor:pointer;font-weight:600}
code {font-size:.87em;background:#e4edeb;padding:.2em;overflow-wrap:anywhere}
pre {margin:1em 0;padding:1em;background:#0a3033;color:#edfffa;border-radius:8px;white-space:pre-wrap;overflow-wrap:anywhere;tab-size:4}
pre code {padding:0;background:none;color:inherit;font:14px/1.6 Consolas,monospace}
@media print {pre {background:white;color:#142d32;border:1px solid #9dbab6} pre code {font-size:9pt}}
@media(max-width:540px){main{padding:1.2em 5%}body{font-size:16px}th,td{min-width:6rem;padding:.45em}}
@media print {img,table {break-inside:avoid} h2,h3{break-after:avoid}.scroll{overflow:visible} body{font-size:11pt}}
</style>
<header><div>MINICAST &nbsp; / &nbsp; SD PRO &nbsp; · &nbsp; 240 × 240</div></header>
<main>
'@
if ($suffix) {
    $before=$before.Replace('lang="uk"','lang="en"').Replace('Екран SD Pro для ПК й Android','SD Pro display for PC and Android')
}
[IO.File]::WriteAllText((Join-Path $root "MiniCast$suffix.html"),$before+$html+'</main></html>',[Text.UTF8Encoding]::new($false))
}
