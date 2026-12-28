const assert = require('node:assert/strict')
const html = require('node:fs').readFileSync(__dirname + '/demo-tvsh.html','utf8')
const source = html.split('<script id="examples">')[1].split('</script>')[0]
const {examples,invoice} = require('node:vm').runInNewContext(source + ';({examples,invoice})')
const expected = [[10000,1800,11800,0],[30000,3900,33900,23900],[6000,480,6480,6480]]
examples.forEach(([label,,lines,paid],i)=>{
 const {net,vat,total,due}=invoice(lines,paid)
 assert.deepEqual([net,vat,total,due],expected[i])
 console.log(label,'OK')
})
assert.equal(invoice([['Test',1,25,18]],0).vat,5)
