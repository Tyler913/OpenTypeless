"""Writes eval/polish-bigvocab.json (WO-87): 25 dictations, each with a 600-term vocabulary that holds the 1-3 terms it
needs (and a near-miss it must not use), the rest unrelated."""
import json, random
random.seed(87)
pre = ["Astra","Bolt","Cedar","Delta","Ember","Flux","Glacier","Harbor","Iris","Juniper","Kestrel","Lumen","Meridian",
       "Nova","Orchid","Pylon","Quartz","Raven","Sable","Tidal","Umber","Vertex","Willow","Xenon","Yarrow","Zephyr"]
suf = ["DB","Cloud","Sync","Lab","Kit","Hub","OS","Flow","Desk","Pay","Mail","Docs","Track","Scan","Link","Grid","Base",
       "Ops","AI","Forge","Cast","Box","Pad"]
zh = ["星河计划","青藤项目","鲲鹏平台","北极星看板","天枢系统","云雀助手","磐石数据库","烛龙引擎","白泽风控","玄武网关",
      "朱雀中台","青龙调度","麒麟客服","凤凰支付","长庚日志","太白搜索","昆仑存储","岱宗监控","祁连推送","秦岭报表"]
pool = [p + s for p in pre for s in suf] + zh
random.shuffle(pool)

cases = [
 # id, input, needed terms, mustContain, mustNotContain (near-misses, put in the vocabulary too), language
 ("bv-zh-k8s", "我们这周把服务都迁到 cooper netties 上了，嗯，下周再看监控", ["Kubernetes"], ["Kubernetes"], ["Kubeflow", "cooper netties"], ["Kubeflow"]),
 ("bv-en-openrouter", "so the open router key expired again, um, can you rotate it before the demo", ["OpenRouter"], ["OpenRouter"], ["open router"], ["OpenRewrite"]),
 ("bv-en-name", "ask pre yanka to look at the pull request before lunch", ["Priyanka"], ["Priyanka"], ["Priyamvada"], ["Priyamvada"]),
 ("bv-mixed-supabase", "数据库我们用 super base，然后 auth 也走它的", ["Supabase"], ["Supabase"], ["Superhuman", "super base"], ["Superhuman"]),
 ("bv-en-vercel", "uh we deploy the front end on versel and the API on fly", ["Vercel", "Fly.io"], ["Vercel"], ["versel", "Verdaccio"], ["Verdaccio"]),
 ("bv-zh-feishu", "会议纪要我已经发到飞书群里了，你看一下", ["飞书"], ["飞书"], ["飞猪"], ["飞猪"]),
 ("bv-en-postgres", "the migration to post gress is done but the indexes are still building", ["PostgreSQL"], ["PostgreSQL"], ["post gress", "PostHog"], ["PostHog"]),
 ("bv-mixed-figma", "设计稿在 fig ma 里，链接我等下发你", ["Figma"], ["Figma"], ["fig ma", "Figment"], ["Figment"]),
 ("bv-en-two-names", "loop in Siobhan and Tadhg on the contract thread", ["Siobhan", "Tadhg"], ["Siobhan", "Tadhg"], ["Shivaun"], ["Shivaun"]),
 ("bv-zh-person", "这个需求让欧阳静来跟，她比较熟", ["欧阳静"], ["欧阳静"], ["欧阳菁"], ["欧阳菁"]),
 ("bv-en-graphql", "we should move the mobile app to graph QL, the rest endpoints are a mess", ["GraphQL"], ["GraphQL"], ["Grafana"], ["Grafana"]),
 ("bv-en-terraform", "can you run terra form plan on the staging workspace", ["Terraform"], ["Terraform"], ["Terragrunt", "terra form"], ["Terragrunt"]),
 ("bv-mixed-notion", "我把 roadmap 写在 notion 里了，嗯，大家有空看看", ["Notion"], ["Notion"], ["Nocodb"], ["NocoDB"]),
 ("bv-en-company", "the call with Anthropic moved to Thursday", ["Anthropic"], ["Anthropic"], ["Anthropy"], ["Anthropy"]),
 ("bv-en-rust", "the parser is in rust and the bindings use pie oh three", ["PyO3"], ["PyO3"], ["pie oh three", "Pyodide"], ["Pyodide"]),
 ("bv-zh-product", "这个版本主要是优化开放无声的启动速度", ["OpenTypeless"], ["OpenTypeless"], ["Typora"], ["Typora"]),
 ("bv-en-swiftui", "the settings window is swift UI now, the old app kit code is gone", ["SwiftUI", "AppKit"], ["SwiftUI", "AppKit"], ["SwiftLint"], ["SwiftLint"]),
 ("bv-mixed-tailwind", "样式全部换成 tail wind 了，CSS 文件可以删掉", ["Tailwind CSS"], ["Tailwind"], ["tail wind", "Tailscale"], ["Tailscale"]),
 ("bv-en-place", "the offsite is in Kitchener this year, not Waterloo", ["Kitchener", "Waterloo"], ["Kitchener", "Waterloo"], ["Kitchenaid"], ["KitchenAid"]),
 ("bv-zh-two-terms", "前端用 next JS，部署在 cloud flare 上面", ["Next.js", "Cloudflare"], ["Next.js", "Cloudflare"], ["Cloudinary"], ["Cloudinary"]),
 ("bv-en-correction", "send it to Marguerite, sorry, to Margaux, she owns the budget", ["Margaux", "Marguerite"], ["Margaux"], ["to Marguerite"], ["Margot"]),
 ("bv-en-stripe", "the webhooks from stripe keep timing out on the checkout service", ["Stripe"], ["Stripe"], ["Stripo"], ["Stripo"]),
 ("bv-mixed-redis", "缓存用 redis，过期时间设成十分钟", ["Redis"], ["Redis"], ["Redash"], ["Redash"]),
 ("bv-en-acronym", "the eks cluster needs a new node group before Monday", ["EKS"], ["EKS"], ["eks cluster"], ["EKSctl"]),
 ("bv-zh-mishear", "把这个任务记到林肯上，周五之前做完", ["Linear"], ["Linear"], ["林肯", "Lineage"], ["Lineage"]),
]
assert len(cases) == 25
out = []
for i, (cid, text, needed, must, mustnot, near) in enumerate(cases):
    filler = [t for t in pool if t not in needed + near][:600 - len(needed) - len(near)]
    vocab = list(filler)
    # The needed terms sit early in the list (old terms), so only being said can keep them in a picked prompt;
    # near-misses go late (new terms), where filling up by recency would take them.
    for k, term in enumerate(needed): vocab.insert(20 + 37 * k + i, term)
    for k, term in enumerate(near): vocab.insert(len(vocab) - 3 - k, term)
    assert len(vocab) == 600 and len(set(vocab)) == 600
    out.append({"id": cid, "input": text, "mustContain": must, "mustNotContain": mustnot, "vocabulary": vocab})
with open("eval/polish-bigvocab.json", "w") as f:
    f.write("[\n" + ",\n".join("  " + json.dumps(c, ensure_ascii=False) for c in out) + "\n]\n")
print("ok", len(out))
