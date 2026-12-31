# 一次投篮练习

两组练习一共投了 **20 次**。如果只看每组的命中率，很容易算错总成绩。

> 每次投篮的权重相同。两组尝试次数不同，不能直接平均两个百分比。

## 先看记录

| 组别 | 命中 | 尝试 | 命中率 |
|---|---:|---:|---:|
| A | 3 | 5 | 60% |
| B | 12 | 15 | 80% |

1. 把命中次数相加，得到 $3+12=15$。
2. 总共投了 $5+15=20$ 次。

$$
p=\frac{3+12}{5+15}=\frac{15}{20}=75\%
$$

## 用代码核对

```python
shots = [(3, 5), (12, 15)]
hits, attempts = map(sum, zip(*shots))
print(f"{hits / attempts:.0%}")  # 75%
```

- 直接取平均会得到 70%。
- 用总命中数除以总次数，结果为 **75%**。

---

[1] 参考 [Python 格式说明](https://docs.python.org/zh-cn/3/library/string.html#format-specification-mini-language)。
